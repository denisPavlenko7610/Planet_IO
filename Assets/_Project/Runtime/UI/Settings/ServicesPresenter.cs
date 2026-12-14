using System;
using VContainer.Unity;

namespace PlanetIO.UI.Settings
{
	public sealed class ServicesPresenter : IStartable, IDisposable
	{
		private readonly IServicesView _view;
		private readonly IPlayGamesService _playGames;
		private readonly ICloudSyncService _cloud;

		public ServicesPresenter(
			IServicesView view,
			IPlayGamesService playGames,
			ICloudSyncService cloud)
		{
			_view = view ?? throw new ArgumentNullException(nameof(view));
			_playGames = playGames ?? throw new ArgumentNullException(nameof(playGames));
			_cloud = cloud ?? throw new ArgumentNullException(nameof(cloud));
		}

		public void Start()
		{
			_view.SignInRequested += OnSignIn;
			_view.LeaderboardsRequested += OnLeaderboards;
			_view.AchievementsRequested += OnAchievements;
			_playGames.StateChanged += Render;

			Render();
		}

		public void Dispose()
		{
			_view.SignInRequested -= OnSignIn;
			_view.LeaderboardsRequested -= OnLeaderboards;
			_view.AchievementsRequested -= OnAchievements;
			_playGames.StateChanged -= Render;
		}

		private void Render()
		{
			_view.ShowServices(new ServicesViewState(
				_playGames.IsAvailable,
				_playGames.IsSignedIn));
		}

		private void OnSignIn() => _cloud.SignIn(true, _ => Render());

		private void OnLeaderboards() => _playGames.ShowLeaderboards();

		private void OnAchievements() => _playGames.ShowAchievements();
	}
}
