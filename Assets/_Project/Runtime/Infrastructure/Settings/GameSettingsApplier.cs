using System;
using RD.Haptics;
using RD.Settings;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO.Infrastructure.Settings
{
	public sealed class GameSettingsApplier : IInitializable, IDisposable
	{
		private readonly ISettingsService _settings;

		public GameSettingsApplier(ISettingsService settings)
		{
			_settings = settings ?? throw new ArgumentNullException(nameof(settings));
		}

		public void Initialize()
		{
			_settings.Changed += OnSettingChanged;
			Apply();
		}

		public void Dispose()
		{
			_settings.Changed -= OnSettingChanged;
			_settings.Flush();
		}

		private void OnSettingChanged(SettingChanged _)
		{
			Apply();
		}

		private void Apply()
		{
			Haptics.IsEnabled = _settings.Get(GameSettingKeys.HapticsEnabled);

			if (!Application.isMobilePlatform)
			{
				QualitySettings.vSyncCount = FrameRateRules.VSyncCount(_settings.Get(GameSettingKeys.VSync));
				Application.targetFrameRate = FrameRateRules.TargetFrameRate(_settings.Get(GameSettingKeys.FrameRateLimit));
			}
		}
	}
}
