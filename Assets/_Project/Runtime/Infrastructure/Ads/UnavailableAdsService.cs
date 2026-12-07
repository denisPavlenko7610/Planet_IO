using System;

namespace PlanetIO.Infrastructure.Ads
{
	public sealed class UnavailableAdsService : IRewardedAdsService, IAdPrivacyService
	{
		public bool CanShowAd => false;

		public bool IsPrivacyOptionsRequired => false;

		public event Action PrivacyOptionsChanged
		{
			add { }
			remove { }
		}

		public void Initialize() { }

		public void LoadAd() { }

		public void Show(Action<bool> onCompleted) => onCompleted?.Invoke(false);

		public void ShowPrivacyOptions() { }
	}
}
