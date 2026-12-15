using System;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO
{
	public sealed class RunResultService : IRunStats, IStartable, ITickable, IDisposable
	{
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
		private readonly LocalPlayerProvider _localPlayers;
		private readonly IProgressionService _progression;
		private readonly IRewardedAdsService _ads;
		private readonly IAnalyticsService _analytics;
		private readonly RunStatsTracker _stats;
		private Player _player;
		private Result _result;
		private float _personalRecordPeak;
		private readonly RunRevivalGate _gate = new();

		public RunResultService(
			IPlayerProfileService profile,
			IRunCompletionService completion,
			LocalPlayerProvider localPlayers,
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
			_stats = new RunStatsTracker(analytics);
		}

		public Result CurrentResult => _result;

		public event Action<Result> DefeatReady;
		public event Action DefeatHidden;
		public event Action<int> DustDoubled;

		public RunSummary Current => _stats.Current;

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
			if (_gate.Advance(Time.unscaledDeltaTime))
			{
				Debug.LogWarning("The server did not answer the revival request in time; the defeat screen is usable again.");
			}

			if (_player == null || !_player.IsSpawned || _player.IsDefeated)
			{
				return;
			}

			if (_gate.IsPlayAgainPending)
			{
				CompletePlayAgain();
			}

			_stats.Advance(Time.deltaTime, _player.DifficultyLevel);
		}

		public void BeginRun()
		{
			KillerName = null;
			KillerTier = 0;
			_stats.Begin(_player);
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
			_gate.ResetContinue();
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
			if (_result == null || _player == null || !_gate.TryBeginPlayAgain())
			{
				return;
			}

			_player.RespawnRpc();
		}

		private void CompletePlayAgain()
		{
			_personalRecordPeak = _player.Capacity;
			_gate.ResetContinue();
			BeginRun();
			ClearResult();
		}

		public void Continue()
		{
			Result result = _result;

			if (result == null || _player == null || !_gate.TryBeginContinue())
			{
				return;
			}

			_ads.Show(granted => OnContinueAdFinished(result, granted));
		}

		private void OnContinueAdFinished(Result result, bool granted)
		{
			TrackAdResult("continue", granted);
			if (_result != result || _player == null)
			{
				return;
			}

			if (!_gate.FinishContinue(granted))
			{
				return;
			}

			_player.ContinueRpc();
		}

		public void DoubleDust()
		{
			Result result = _result;

			if (result == null || !_gate.TryBeginDoubleDust(result.Reward.DustGained))
			{
				return;
			}

			_ads.Show(granted => OnDoubleDustAdFinished(result, granted));
		}

		private void OnDoubleDustAdFinished(Result result, bool granted)
		{
			TrackAdResult("dust_x2", granted);
			if (_result != result)
			{
				return;
			}

			if (!_gate.FinishDoubleDust(granted))
			{
				return;
			}

			_progression.AddDust(result.Reward.DustGained);
			DustDoubled?.Invoke(result.Reward.DustGained * DustRules.DoubleMultiplier);
		}

		private void CompleteRun()
		{
			if (_result != null || _player == null)
			{
				return;
			}

			int score = ScoreRules.CapacityToScore(Mathf.Max(_personalRecordPeak, _player.Capacity));
			_profile.SubmitScore(score);
			bool canContinue = !_gate.ContinueUsed && _ads.CanShowAd;
			if (canContinue)
			{
				_analytics.Track(AnalyticsEvents.AdOffered, ("placement", "continue"));
			}

			RunSummary summary = Current;
			RunReward reward = _completion.Complete(summary, KillerTier);
			bool canDoubleDust = AdPolicy.ShowsAds && reward.DustGained > 0 && _ads.CanShowAd;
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
			_gate.ClearPending();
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

			_stats.TrackCapacity(capacity, _player.IsDefeated);
		}

		private void OnKilled(string victimName, int score)
		{
			_stats.CountKill();
		}

		private void OnTierChanged(int tier)
		{
			_stats.TrackTier(tier);
		}

		private void OnPerksChanged(ushort mask)
		{
			_stats.TrackPerks(mask);
		}

		private void OnPerkOfferShown(PerkId[] perks, float seconds)
		{
			_stats.TrackPerkOffer(perks);
		}

		private void OnRevived()
		{
			if (_gate.IsPlayAgainPending)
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
