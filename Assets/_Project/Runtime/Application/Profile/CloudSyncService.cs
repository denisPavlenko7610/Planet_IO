using System;
using System.Linq;
using UnityEngine;

namespace PlanetIO
{
	public sealed class CloudSyncService : ICloudSyncService, IDisposable
	{
		public const float MinUploadIntervalSeconds = 60f;
		public const float SyncTimeoutSeconds = 90f;

		private readonly IPlayGamesService _playGames;
		private readonly IServiceStateService _stateService;
		private readonly ProgressionService _progression;
		private readonly PlayerProfileService _profile;
		private readonly IAnalyticsService _analytics;
		private bool _applyingCloud;
		private bool _busy;
		private bool _synced;
		private bool _uploadPending;
		private bool _flushRequested;
		private float _lastUploadAt = float.NegativeInfinity;
		private float _busySince;
		private int _attempt;
		private bool _disposed;

		public CloudSyncService(
			IPlayGamesService playGames,
			IServiceStateService stateService,
			ProgressionService progression,
			PlayerProfileService profile,
			IAnalyticsService analytics)
		{
			_playGames = playGames ?? throw new ArgumentNullException(nameof(playGames));
			_stateService = stateService ?? throw new ArgumentNullException(nameof(stateService));
			_progression = progression ?? throw new ArgumentNullException(nameof(progression));
			_profile = profile ?? throw new ArgumentNullException(nameof(profile));
			_analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
			Clock = () => Time.realtimeSinceStartup;
			_progression.Changed += MarkUploadPending;
			_profile.Changed += MarkUploadPending;
			_stateService.Changed += MarkUploadPending;
		}

		public Func<float> Clock { get; set; }

		public bool IsSynced => _synced;

		public bool IsBusy => _busy;

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_attempt++;
			_busy = false;
			_progression.Changed -= MarkUploadPending;
			_profile.Changed -= MarkUploadPending;
			_stateService.Changed -= MarkUploadPending;
		}

		private void MarkUploadPending()
		{
			if (!_applyingCloud)
			{
				_uploadPending = true;
			}
		}

		public void SignIn(bool interactive, Action<bool> completed = null)
		{
			if (!_playGames.IsAvailable)
			{
				completed?.Invoke(false);

				return;
			}

			_playGames.SignIn(interactive, ok =>
			{
				if (_disposed)
				{
					return;
				}

				_analytics.Track(AnalyticsEvents.SignIn, ("ok", ok ? 1 : 0), ("auto", interactive ? 0 : 1));
				if (ok)
				{
					SyncNow();
				}

				completed?.Invoke(ok);
			});
		}

		public void RequestUpload()
		{
			_uploadPending = true;
			if (!_synced || Clock() - _lastUploadAt >= MinUploadIntervalSeconds)
			{
				SyncNow();
			}
		}

		public void FlushPending()
		{
			if (_disposed || !_uploadPending || !_playGames.IsSignedIn)
			{
				return;
			}

			if (IsBusyWithLiveAttempt())
			{
				_flushRequested = true;

				return;
			}

			SyncNow();
		}

		public void SyncNow()
		{
			if (_disposed ||
				!_playGames.IsSignedIn ||
				IsBusyWithLiveAttempt() ||
				!_stateService.IsLoaded ||
				_progression.IsWriteSuspended)
			{
				return;
			}

			_busy = true;
			_busySince = Clock();
			int attempt = ++_attempt;
			string outcome = null;
			bool writing = false;
			_playGames.SyncCloud(bytes =>
			{
				if (attempt != _attempt)
				{
					return null;
				}

				try
				{
					return MergeWithCloud(bytes, out outcome, out writing);
				}
				catch (Exception exception)
				{
					Debug.LogException(exception);
					outcome = null;
					writing = false;

					return null;
				}
			}, TimeSpan.FromSeconds(Mathf.Max(0f, Clock())), ok =>
			{
				if (attempt != _attempt)
				{
					return;
				}

				bool synced = ok && outcome != null;
				if (synced)
				{
					_synced = true;
					if (writing)
					{
						_lastUploadAt = Clock();
					}
				}
				else
				{
					_uploadPending = true;
				}

				Finish(synced ? outcome : "failed", synced);
			});
		}

		private bool IsBusyWithLiveAttempt()
		{
			return _busy && Clock() - _busySince < SyncTimeoutSeconds;
		}

		private byte[] MergeWithCloud(byte[] bytes, out string outcome, out bool writing)
		{
			outcome = null;
			writing = false;
			CloudSaveData cloud = CloudSaveRules.Deserialize(bytes);
			CloudMergeResult result = CloudSaveRules.Merge(Capture(), cloud);
			if (result.Data == null)
			{
				return null;
			}

			if (result.ChangesLocal)
			{
				_applyingCloud = true;
				try
				{
					Apply(result.Data);
				}
				finally
				{
					_applyingCloud = false;
				}
			}

			CloudSaveData merged = Capture();
			bool refreshPlatformData = !_synced || result.ChangesLocal;
			if (refreshPlatformData)
			{
				PushAchievements();
			}

			if (refreshPlatformData || cloud == null ||
				merged.RankedTotalKills != cloud.RankedTotalKills ||
				merged.RankedBestScore != cloud.RankedBestScore)
			{
				_playGames.ReportScore(LeaderboardKind.TotalKills, merged.RankedTotalKills);
				if (merged.RankedBestScore <= ScoreValidationRules.MaxScore)
				{
					_playGames.ReportScore(LeaderboardKind.PeakMass, merged.RankedBestScore);
				}
			}

			_uploadPending = false;
			writing = result.ChangesCloud || merged.ToJson() != result.Data.ToJson();
			outcome = result.ChangesLocal
				? (writing ? "merged" : "downloaded")
				: (writing ? "uploaded" : "same");

			return writing ? CloudSaveRules.Serialize(merged) : null;
		}

		private void Finish(string result, bool ok)
		{
			_busy = false;
			bool flush = _flushRequested;
			_flushRequested = false;
			_analytics.Track(AnalyticsEvents.CloudSync, ("result", result), ("ok", ok ? 1 : 0));
			if (ok && flush)
			{
				FlushPending();
			}
		}

		private CloudSaveData Capture()
		{
			ServiceState state = _stateService.State;
			CloudSaveData data = new CloudSaveData
			{
				Progression = _progression.ExportState(),
				TotalKills = state.TotalKills,
				RankedTotalKills = state.RankedTotalKills,
				RankedBestScore = state.RankedBestScore,
				Achievements = state.Achievements.ToArray()
			};
			_profile.ExportCloud(data);

			return data;
		}

		private void Apply(CloudSaveData data)
		{
			ServiceState state = _stateService.State;
			_progression.ImportState(data.Progression);
			_profile.ImportCloud(data);
			state.TotalKills = Math.Max(state.TotalKills, data.TotalKills);
			state.RankedTotalKills = Math.Max(state.RankedTotalKills, data.RankedTotalKills);
			state.RankedBestScore = Math.Max(state.RankedBestScore, data.RankedBestScore);
			state.MergeAchievements(data.Achievements);
			_stateService.MarkDirty();
		}

		private void PushAchievements()
		{
			ServiceState state = _stateService.State;
			foreach (AchievementKind kind in Enum.GetValues(typeof(AchievementKind)))
			{
				if (state.HasAchievement(kind))
				{
					_playGames.Unlock(kind);
				}
			}
		}
	}
}
