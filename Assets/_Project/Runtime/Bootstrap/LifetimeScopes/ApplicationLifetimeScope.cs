using System;
using System.Threading;
using RD.Foundation;
using System.IO;
using RD.Save;
using RD.AddressableAssets;
using RD.Attributes;
using PlanetIO.Infrastructure.Ads;
using PlanetIO.Infrastructure.Analytics;
using PlanetIO.Infrastructure.Audio;
using PlanetIO.Infrastructure.Networking;
using PlanetIO.Infrastructure.Loading;
using PlanetIO.Infrastructure.Localization;
using PlanetIO.Infrastructure.PlayGames;
using PlanetIO.Infrastructure.Review;
using PlanetIO.Infrastructure.Services;
using PlanetIO.Infrastructure.Settings;
using RD.Localization;
using RD.Settings;
using PlanetIO.Infrastructure.Mobile;
using Unity.Netcode;
using UnityEngine.Localization;
using RD.SceneFlow;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace PlanetIO.Bootstrap
{
	[DefaultExecutionOrder(-6000)]
	[DisallowMultipleComponent]
	public sealed partial class ApplicationLifetimeScope : LifetimeScope
	{
		private static ApplicationLifetimeScope _activeScope;

#if UNITY_ANDROID && !UNITY_EDITOR
		private UnityLocalizationProvider _androidLocalization;
#endif

		[SerializeField, Assign] private NetworkManager _networkManager;
		[SerializeField, Assign] private SceneCatalog _sceneCatalog;
		[SerializeField] private SfxCatalog _sfxCatalog;
		[SerializeField] private PlanetSkinCatalog _skinCatalog;

		protected override void Awake()
		{
			if (_activeScope != null && _activeScope != this)
			{
				Destroy(gameObject);

				return;
			}

#if UNITY_WEBGL && !UNITY_EDITOR
			WebGLInput.captureAllKeyboardInput = false;
#endif

			_activeScope = this;
			_networkManager ??= GetComponent<NetworkManager>();
			DontDestroyOnLoad(gameObject);
#if UNITY_ANDROID && !UNITY_EDITOR
			_ = InitializeAndroidScopeAsync();
#else
			base.Awake();
#endif
		}

#if UNITY_ANDROID && !UNITY_EDITOR
		private async Awaitable InitializeAndroidScopeAsync()
		{
			CancellationToken scopeToken = destroyCancellationToken;
			using CancellationTokenSource timeout =
				CancellationTokenSource.CreateLinkedTokenSource(scopeToken);
			timeout.CancelAfter(TimeSpan.FromSeconds(60));

			try
			{
				_androidLocalization = CreateLocalizationProvider();
				await _androidLocalization.InitializeAsync(timeout.Token);
				scopeToken.ThrowIfCancellationRequested();
				base.Awake();
			}
			catch (OperationCanceledException) when (scopeToken.IsCancellationRequested)
			{
			}
			catch (OperationCanceledException) when (timeout.IsCancellationRequested)
			{
				UnityLogger.LogException(new TimeoutException("Android localization did not initialize within 60 seconds."));
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);
			}
		}
#endif

		protected override void Configure(IContainerBuilder builder)
		{
			if (_networkManager == null)
			{
				throw new MissingComponentException($"{nameof(ApplicationLifetimeScope)} requires {nameof(NetworkManager)} on the same GameObject.");
			}

			if (_sceneCatalog == null)
			{
				throw new InvalidOperationException($"{nameof(ApplicationLifetimeScope)} requires a {nameof(SceneCatalog)}.");
			}

			if (_sfxCatalog == null)
			{
				throw new MissingComponentException($"{nameof(ApplicationLifetimeScope)} requires a {nameof(SfxCatalog)}.");
			}

			if (_skinCatalog == null)
			{
				throw new MissingComponentException($"{nameof(ApplicationLifetimeScope)} requires a {nameof(PlanetSkinCatalog)}.");
			}

			builder.RegisterComponent(_networkManager);
			builder.RegisterInstance(_sceneCatalog);
			builder.Register<SceneFlow>(resolver => new SceneFlow(
					resolver.Resolve<SceneCatalog>()),
				Lifetime.Singleton)
				.As<ISceneFlow>();
			builder.Register<SaveStore>(_ => new SaveStore(
				Path.Combine(Application.persistentDataPath, "Saves")
				), Lifetime.Singleton);
			builder.Register<PlayerProfileService>(Lifetime.Singleton).AsSelf().As<IPlayerProfileService>();
			builder.Register<LocalAnalyticsService>(Lifetime.Singleton).AsSelf().As<IAnalyticsService>();
			builder.Register<ProgressionService>(Lifetime.Singleton).AsSelf().As<IProgressionService>();
			builder.Register<AddressableService>(Lifetime.Singleton);
			builder.Register<IKeyValueStore>(_ => new PlayerPrefsKeyValueStore(GameSettingKeys.StorePrefix), Lifetime.Singleton);
			builder.Register<SettingsService>(Lifetime.Singleton).As<ISettingsService>();
			builder.RegisterEntryPoint<GameSettingsApplier>();
#if UNITY_ANDROID && !UNITY_EDITOR
			builder.RegisterInstance(_androidLocalization);
#else
			builder.Register<UnityLocalizationProvider>(_ => CreateLocalizationProvider(), Lifetime.Singleton);
#endif
			builder.Register<ILocalizationService>(resolver =>
			{
				UnityLocalizationProvider provider = resolver.Resolve<UnityLocalizationProvider>();
#if !UNITY_ANDROID || UNITY_EDITOR
				provider.Initialize();
#endif

				return new LocalizationService(provider);
			}, Lifetime.Singleton);
			builder.Register<SettingsRoomPreferences>(Lifetime.Singleton).As<IRoomPreferences>();
			builder.Register<AddressableContentService>(Lifetime.Singleton).As<IContentInitializationService>();
			builder.RegisterInstance(_sfxCatalog);
			builder.RegisterInstance(_skinCatalog);
			builder.Register<SfxPlayer>(Lifetime.Singleton).As<ISfxPlayer>();
			builder.Register<AdMobRewardedService>(Lifetime.Singleton).AsSelf().As<IRewardedAdsService>().As<IAdPrivacyService>();
			builder.Register<ServiceStateService>(Lifetime.Singleton).As<IServiceStateService>();
			builder.Register<PlayGamesService>(Lifetime.Singleton).As<IPlayGamesService>();
			builder.Register<PlayReviewService>(Lifetime.Singleton).As<IReviewService>();
			builder.Register<RunDifficultyProvider>(Lifetime.Singleton).As<IRunDifficultyProvider>();
			builder.Register<CloudSyncService>(Lifetime.Singleton).As<ICloudSyncService>();
			builder.Register<PostRunService>(Lifetime.Singleton).As<IPostRunService>();
			builder.Register<RunCompletionService>(Lifetime.Singleton).As<IRunCompletionService>();
			builder.RegisterEntryPoint<AddressableMusicService>();
			builder.RegisterEntryPoint<NetworkSessionService>()
				.AsSelf()
				.As<INetworkSessionService>();

			builder.RegisterEntryPoint<MobileRuntimeService>();
			builder.RegisterEntryPoint<ApplicationBootstrap>();
		}

		private static UnityLocalizationProvider CreateLocalizationProvider()
		{
			UnityLocalizationProvider provider = new(new LocalizedStringTable(LocalizationKeys.TableName));
			provider.LocaleChanged += change => SystemFontFallback.EnsureFor(change.CurrentLocale);

			return provider;
		}

		private async void OnApplicationPause(bool paused)
		{
			if (!paused || Container == null) return;
			try
			{
				await Container.Resolve<PlayerProfileService>().FlushAsync();
				await Container.Resolve<ProgressionService>().FlushAsync();
				await Container.Resolve<IServiceStateService>().FlushAsync();
				Container.Resolve<ICloudSyncService>().FlushPending();
			}
			catch (Exception exception) { UnityLogger.LogException(exception); }
		}

		protected override void OnDestroy()
		{
			if (_activeScope == this)
			{
				_activeScope = null;
			}

			base.OnDestroy();
#if UNITY_ANDROID && !UNITY_EDITOR
			_androidLocalization?.Dispose();
#endif
		}
	}
}
