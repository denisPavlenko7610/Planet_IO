using System;
using System.Collections.Generic;
using System.Threading;
using PlanetIO.Application;
using RD.Foundation;
using RD.SceneFlow;
using RD.Startup;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO.Bootstrap
{
	public sealed class ApplicationBootstrap : IStartable, IDisposable
	{
		private const string ProfileStep = "profile";
		private const string ProgressionStep = "progression";
		private const string ServiceStateStep = "service-state";
		private const string MenuStep = "menu";

		private readonly ISceneFlow _sceneFlow;
		private readonly IRewardedAdsService _rewardedAdsService;
		private readonly IContentInitializationService _content;
		private readonly ProgressionService _progression;
		private readonly ICloudSyncService _cloud;
		private readonly IAnalyticsService _analytics;
		private readonly StartupPipeline _pipeline;
		private readonly AsyncGate _lifecycle = new();
		private readonly CancellationTokenSource _lifetime = new();
		private bool _disposed;

		public ApplicationBootstrap(
			IContentInitializationService content,
			ISceneFlow sceneFlow,
			IRewardedAdsService rewardedAdsService,
			PlayerProfileService profile,
			ProgressionService progression,
			IServiceStateService serviceState,
			ICloudSyncService cloud,
			IAnalyticsService analytics)
		{
			_content = content ?? throw new ArgumentNullException(nameof(content));
			_sceneFlow = sceneFlow ?? throw new ArgumentNullException(nameof(sceneFlow));
			_rewardedAdsService = rewardedAdsService ?? throw new ArgumentNullException(nameof(rewardedAdsService));
			_progression = progression ?? throw new ArgumentNullException(nameof(progression));
			_cloud = cloud ?? throw new ArgumentNullException(nameof(cloud));
			_analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
			ArgumentNullException.ThrowIfNull(profile);
			ArgumentNullException.ThrowIfNull(serviceState);

			_pipeline = new StartupPipeline(new IStartupStep[]
			{
				new ApplicationStep(ProfileStep, Array.Empty<string>(), profile.InitializeAsync, profile.FlushAsync),
				new ApplicationStep(ProgressionStep, new[] { ProfileStep }, progression.InitializeAsync, progression.FlushAsync),
				new ApplicationStep(ServiceStateStep, new[] { ProgressionStep }, serviceState.InitializeAsync, serviceState.FlushAsync),
				new ApplicationStep(MenuStep, new[] { ServiceStateStep }, EnterMenuAsync)
			});
		}

		public void Start() => _ = StartAsync();

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			try
			{
				_lifetime.Cancel();
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);
			}
			finally
			{
				_ = StopAsync();
			}
		}

		private async Awaitable StartAsync()
		{
			using (await _lifecycle.EnterAsync())
			{
				if (_disposed)
				{
					return;
				}

				try
				{
					await _pipeline.StartAsync(_lifetime.Token);
				}
				catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
				{
				}
				catch (Exception exception)
				{
					UnityLogger.LogException(exception);
				}
			}
		}

		private async Awaitable EnterMenuAsync(CancellationToken cancellationToken)
		{
			_analytics.Track(AnalyticsEvents.SessionStart, ("rank", _progression.Rank), ("streak", _progression.StreakDays));
			await _content.InitializeAsync();
			cancellationToken.ThrowIfCancellationRequested();

			_rewardedAdsService.Initialize();
			_cloud.SignIn(false);
			if (_sceneFlow.IsLoaded(SceneIds.Boot))
			{
				await _sceneFlow.ChangeSceneAsync(SceneIds.Menu, cancellationToken);
			}
		}

		private async Awaitable StopAsync()
		{
			using (await _lifecycle.EnterAsync())
			{
				try
				{
					await _pipeline.StopAsync();
				}
				catch (Exception exception)
				{
					UnityLogger.LogException(exception);
				}
				finally
				{
					_lifetime.Dispose();
				}
			}
		}

		private sealed class ApplicationStep : StartupStep
		{
			private readonly Func<CancellationToken, Awaitable> _start;
			private readonly Func<Awaitable> _stop;

			public ApplicationStep(
				string id,
				IReadOnlyList<string> dependencies,
				Func<CancellationToken, Awaitable> start,
				Func<Awaitable> stop = null) : base(id)
			{
				Dependencies = dependencies;
				_start = start;
				_stop = stop;
			}

			public override IReadOnlyList<string> Dependencies { get; }

			public override Awaitable StartAsync(CancellationToken cancellationToken) => _start(cancellationToken);

			public override Awaitable StopAsync(CancellationToken cancellationToken) =>
				_stop?.Invoke() ?? AwaitableExtensions.Completed;
		}
	}
}
