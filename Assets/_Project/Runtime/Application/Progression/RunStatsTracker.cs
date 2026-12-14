using System;
using UnityEngine;

namespace PlanetIO
{
	internal sealed class RunStatsTracker
	{
		private readonly IAnalyticsService _analytics;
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

		public RunStatsTracker(IAnalyticsService analytics)
		{
			_analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
		}

		public RunSummary Current => new(
			_runId,
			_duration,
			ScoreRules.CapacityToScore(_peakCapacity),
			_peakTier,
			_kills,
			_perksPicked,
			_usedEasyDifficulty);

		public void Begin(Player player)
		{
			_runId = Math.Max(_runId + 1, DateTime.UtcNow.Ticks);
			_runIndex++;
			_duration = 0f;
			_peakCapacity = player != null ? player.Capacity : 0f;
			_peakTier = player != null ? Mathf.Max(TierRules.MinTier, player.Tier) : TierRules.MinTier;
			_lastTier = _peakTier;
			_kills = 0;
			_perksPicked = 0;
			_usedEasyDifficulty = player != null && player.DifficultyLevel == BotDifficulty.Easy;
			_lastPerkMask = 0;
			_analytics.Track(AnalyticsEvents.RunStart, ("run_index", _runIndex));
		}

		public void Advance(float deltaTime, BotDifficulty difficulty)
		{
			_duration += deltaTime;
			_usedEasyDifficulty |= difficulty == BotDifficulty.Easy;
		}

		public void TrackCapacity(float capacity, bool defeated)
		{
			if (!defeated)
			{
				_peakCapacity = Mathf.Max(_peakCapacity, capacity);
			}
		}

		public void CountKill()
		{
			_kills++;
		}

		public void TrackTier(int tier)
		{
			if (tier > _lastTier)
			{
				_analytics.Track(AnalyticsEvents.TierUp, ("tier", tier), ("time_in_run_s", Mathf.RoundToInt(_duration)));
			}

			_lastTier = tier;
			_peakTier = Mathf.Max(_peakTier, tier);
		}

		public void TrackPerks(ushort mask)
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

		public void TrackPerkOffer(PerkId[] perks)
		{
			_analytics.Track(
				AnalyticsEvents.PerkOffered,
				("tier", _lastTier),
				("perk_ids", string.Join(",", Array.ConvertAll(perks, perk => (int)perk))));
		}
	}
}
