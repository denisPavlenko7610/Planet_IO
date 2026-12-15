using System;

namespace PlanetIO.Infrastructure.Ads
{
	public sealed class NoAdsRewardedService : IRewardedAdsService, IAdPrivacyService
	{
		public event Action PrivacyOptionsChanged
		{
			add { }
			remove { }
		}

		public bool IsPrivacyOptionsRequired => false;

		public bool CanShowAd => true;

		public void Initialize()
		{
		}

		public void LoadAd()
		{
		}

		public void Show(Action<bool> onCompleted)
		{
			onCompleted?.Invoke(true);
		}

		public void ShowPrivacyOptions()
		{
		}
	}
}
