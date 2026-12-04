using System;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO.Application
{
	public sealed class RunResultService : IRunStats, IStartable, ITickable, IDisposable
	{
		private enum ReviveAction
		{
			None,
			Continue,
			PlayAgain
		}

		public sealed class Result
		{
			public Result(
				RunSummary summary, RunReward reward, int score, int bestScore, string killerName,
				bool canContinue, bool canDoubleDust)
			{
				Summary = summary;
				Reward = reward;
				Score = score;
				BestScore = bestScore;
				KillerName = killerName;
				CanContinue = canContinue;
				CanDoubleDust = canDoubleDust;
			}

			public RunSummary Summary { get; }
			public RunReward Reward { get; }
			public int Score { get; }
			public int BestScore { get; }
			public string KillerName { get; }
			public bool CanContinue { get; }
			public bool CanDoubleDust { get; }
		}

		private readonly IPlayerProfileService _profile;
		private readonly IRunCompletionService _completion;
		private readonly ILocalPlayerProvider _localPlayers;
		private readonly IProgressionService _progression;
		private readonly IRewardedAdsService _ads;
		private readonly IAnalyticsService _analytics;
		private Player _player;
		private Result _result;
		private float _personalRecordPeak;
		private long _runId;
		private int _runIndex;
		private float _duration;
		private float _peakCapacity;
		private int _peakTier = TierRules.MinTier;
		private int _lastTier = TierRules.MinTier;
		private int _kills;
		private int _perksPicked;
		private bool _usedEasyDifficulty;
		private ushort _lastPerkMask;
		private bool _continueUsed;
		private ReviveAction _pendingRevive;
		private bool _dustPending;
		private bool _dustClaimed;

		public RunResultService(
			IPlayerProfileService profile,
			IRunCompletionService completion,
			ILocalPlayerProvider localPlayers,
			IProgressionService progression,
			IRewardedAdsService ads,
			IAnalyticsService analytics)
		{
			_profile = profile;
			_completion = completion;
			_localPlayers = localPlayers;
			_progression = progression;
			_ads = ads;
			_analytics = analytics;
		}

		public Result CurrentResult => _result;

		public event Action<Result> DefeatReady;
		public event Action DefeatHidden;
		public event Action<int> DustDoubled;

		public RunSummary Current => new(
			_runId,
			_duration,
			Constants.CapacityToScore(_peakCapacity),
			_peakTier,
			_kills,
			_perksPicked,
			_usedEasyDifficulty);

		public string KillerName { get; private set; }

		public int KillerTier { get; private set; }

		public void Start()
		{
			Player.DefeatAnnounced += OnDefeatAnnounced;
			_localPlayers.LocalPlayerChanged += BindPlayer;
			BindPlayer(_localPlayers.LocalPlayer);
		}

		public void Dispose()
		{
			Player.DefeatAnnounced -= OnDefeatAnnounced;
			_localPlayers.LocalPlayerChanged -= BindPlayer;
			BindPlayer(null);
		}

		public void Tick()
		{
			if (_player == null || !_player.IsSpawned || _player.IsDefeated)
			{
				return;
			}

			if (_pendingRevive == ReviveAction.PlayAgain)
			{
				CompletePlayAgain();
			}

			_duration += Time.deltaTime;
			_usedEasyDifficulty |= _player.DifficultyLevel == BotDifficulty.Easy;
		}

		public void BeginRun()
		{
			_runId = Math.Max(_runId + 1, DateTime.UtcNow.Ticks);
			_runIndex++;
			_duration = 0f;
			_peakCapacity = _player != null ? _player.Capacity : 0f;
			_peakTier = _player != null ? Mathf.Max(TierRules.MinTier, _player.Tier) : TierRules.MinTier;
			_lastTier = _peakTier;
			_kills = 0;
			_perksPicked = 0;
			_usedEasyDifficulty = _player != null && _player.DifficultyLevel == BotDifficulty.Easy;
			_lastPerkMask = 0;
			KillerName = null;
			KillerTier = 0;
			_analytics.Track(AnalyticsEvents.RunStart, ("run_index", _runIndex));
		}

		private void BindPlayer(Player player)
		{
			if (_player != null)
			{
				_player.Defeated -= CompleteRun;
				_player.Revived -= OnRevived;
				_player.Killed -= OnKilled;
				_player.TierChanged -= OnTierChanged;
				_player.PerksChanged -= OnPerksChanged;
				_player.PerkOfferShown -= OnPerkOfferShown;
				_player.CapacityChanged -= TrackCapacity;
			}

			ClearResult();
			_player = player;
			_personalRecordPeak = 0f;
			_continueUsed = false;
			if (_player == null)
			{
				return;
			}

			_player.Defeated += CompleteRun;
			_player.Revived += OnRevived;
			_player.CapacityChanged += TrackCapacity;
			_player.Killed += OnKilled;
			_player.TierChanged += OnTierChanged;
			_player.PerksChanged += OnPerksChanged;
			_player.PerkOfferShown += OnPerkOfferShown;
			_personalRecordPeak = _player.Capacity;
			BeginRun();

			if (_player.IsDefeated)
			{
				CompleteRun();
			}
		}

		public void PlayAgain()
		{
			if (_result == null || _player == null || _pendingRevive != ReviveAction.None)
			{
				return;
			}

			_pendingRevive = ReviveAction.PlayAgain;
			_player.RespawnRpc();
		}

		private void CompletePlayAgain()
		{
			// A guest can receive the revive event before replicated mass and tier. Start the run in Tick.
			_personalRecordPeak = _player.Capacity;
			_continueUsed = false;
			BeginRun();
			ClearResult();
		}

		public void Continue()
		{
			Result result = _result;

			if (result == null || _player == null || _continueUsed || _pendingRevive != ReviveAction.None)
			{
				return;
			}

			_pendingRevive = ReviveAction.Continue;
			_ads.Show(granted => OnContinueAdFinished(result, granted));
		}

		private void OnContinueAdFinished(Result result, bool granted)
		{
			TrackAdResult("continue", granted);
			if (_result != result || _player == null)
			{
				return;
			}

			if (!granted)
			{
				_pendingRevive = ReviveAction.None;

				return;
			}

			_continueUsed = true;
			_player.ContinueRpc();
		}

		public void DoubleDust()
		{
			Result result = _result;

			if (result == null || _dustPending || _dustClaimed || _pendingRevive == ReviveAction.PlayAgain || result.Reward.DustGained <= 0)
			{
				return;
			}

			_dustPending = true;
			_ads.Show(granted => OnDoubleDustAdFinished(result, granted));
		}

		private void OnDoubleDustAdFinished(Result result, bool granted)
		{
			TrackAdResult("dust_x2", granted);
			if (_result != result)
			{
				return;
			}

			_dustPending = false;
			if (!granted)
			{
				return;
			}

			_dustClaimed = true;
			_progression.AddDust(result.Reward.DustGained);
			DustDoubled?.Invoke(result.Reward.DustGained * DustRules.DoubleMultiplier);
		}

		private void CompleteRun()
		{
			if (_result != null || _player == null)
			{
				return;
			}

			int score = Constants.CapacityToScore(Mathf.Max(_personalRecordPeak, _player.Capacity));
			_profile.SubmitScore(score);
			bool canContinue = !_continueUsed && _ads.CanShowAd;
			if (canContinue)
			{
				_analytics.Track(AnalyticsEvents.AdOffered, ("placement", "continue"));
			}

			RunSummary summary = Current;
			RunReward reward = _completion.Complete(summary, KillerTier);
			bool canDoubleDust = reward.DustGained > 0 && _ads.CanShowAd;
			if (canDoubleDust)
			{
				_analytics.Track(AnalyticsEvents.AdOffered, ("placement", "dust_x2"));
			}

			_result = new Result(summary, reward, score, _profile.BestScore, KillerName, canContinue, canDoubleDust);
			DefeatReady?.Invoke(_result);
		}

		private void ClearResult()
		{
			bool hadResult = _result != null;
			_result = null;
			_pendingRevive = ReviveAction.None;
			_dustPending = false;
			_dustClaimed = false;
			if (hadResult)
			{
				DefeatHidden?.Invoke();
			}
		}

		private void TrackCapacity(float capacity)
		{
			if (_result == null)
			{
				_personalRecordPeak = Mathf.Max(_personalRecordPeak, capacity);
			}

			if (!_player.IsDefeated)
			{
				_peakCapacity = Mathf.Max(_peakCapacity, capacity);
			}
		}

		private void OnKilled(string victimName, int score)
		{
			_kills++;
		}

		private void OnTierChanged(int tier)
		{
			if (tier > _lastTier)
			{
				_analytics.Track(AnalyticsEvents.TierUp, ("tier", tier), ("time_in_run_s", Mathf.RoundToInt(_duration)));
			}

			_lastTier = tier;
			_peakTier = Mathf.Max(_peakTier, tier);
		}

		private void OnPerksChanged(ushort mask)
		{
			ushort added = (ushort)(mask & ~_lastPerkMask);
			for (int id = 0; id < PerkRules.Count; id++)
			{
				if ((added & (1 << id)) != 0)
				{
					_perksPicked++;
					_analytics.Track(AnalyticsEvents.PerkPicked, ("perk_id", id), ("tier", _lastTier));
				}
			}

			_lastPerkMask = mask;
		}

		private void OnPerkOfferShown(PerkId[] perks, float seconds)
		{
			_analytics.Track(
				AnalyticsEvents.PerkOffered,
				("tier", _lastTier),
				("perk_ids", string.Join(",", Array.ConvertAll(perks, perk => (int)perk))));
		}

		private void OnRevived()
		{
			if (_pendingRevive == ReviveAction.PlayAgain)
			{
				return;
			}

			KillerName = null;
			KillerTier = 0;
			ClearResult();
		}

		private void OnDefeatAnnounced(Player.DefeatAnnouncement announcement)
		{
			if (_player != null && announcement.VictimClientId == _player.OwnerClientId)
			{
				KillerName = announcement.KillerName;
				KillerTier = announcement.KillerTier;
			}
		}

		private void TrackAdResult(string placement, bool granted)
		{
			_analytics.Track(AnalyticsEvents.AdResult, ("placement", placement), ("accepted", 1), ("completed", granted ? 1 : 0));
		}
	}
}
