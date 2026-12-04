using RD.Foundation;
using System;
using VContainer;
using System.Threading;
using PlanetIO.Core.Contracts.Loading;
using PlanetIO.Pooling;
using Unity.Netcode;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO.Application
{
    public sealed class GameFlowService : IGameStateService, IAsyncStartable, ITickable, IDisposable
    {
		private const double GuestReadinessTimeoutSeconds = 15d;

        private readonly FoodSpawner _foodSpawner;
		private readonly MatchWorldInitializer _worldInitializer;
        private readonly FoodPool _foodsPool;
        private readonly NetworkManager _networkManager;
        private readonly NetworkWorldReadyState _worldReadyState;
        private readonly IGameLoadingView _loadingView;
		private INetworkSessionService _session;

		[Inject]
		public void ConfigureSession(INetworkSessionService session) => _session = session;

		private double _guestReadinessDeadline = double.PositiveInfinity;

        public GameFlowService(
			FoodSpawner pointSpawner,
			CometSpawner cometSpawner,
			EnemySpawner enemySpawner,
			FoodPool pointsPool,
			ObjectPool<Comet> cometsPool,
			ObjectPool<Enemy> enemyPool,
			NetworkManager networkManager,
			NetworkWorldReadyState worldReadyState,
			IGameLoadingView loadingView
		)
        {
            _foodSpawner = pointSpawner ?? throw new ArgumentNullException(nameof(pointSpawner));
			_foodsPool = pointsPool ?? throw new ArgumentNullException(nameof(pointsPool));
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            _worldReadyState = worldReadyState ?? throw new ArgumentNullException(nameof(worldReadyState));
			_loadingView = loadingView ?? throw new ArgumentNullException(nameof(loadingView));
			_worldInitializer = new MatchWorldInitializer(
				_foodSpawner, cometSpawner, enemySpawner, _foodsPool, cometsPool, enemyPool, _worldReadyState);
        }

        public event Action<GameState, GameState> StateChanged;

        public GameState State { get; private set; } = GameState.None;
        public bool IsGameplayActive => State == GameState.Playing;

		public async Awaitable StartAsync(CancellationToken cancellation = default)
		{
			OrbitClock.UseSoloTime(_session?.Mode == NetworkSessionMode.SinglePlayer);
			TransitionTo(GameState.Initializing);
			_loadingView.Show();

			bool initialized;
			try
			{
				initialized = await InitializeWorldAsync(cancellation);
			}
			catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
			{
				if (State != GameState.ShuttingDown)
				{
					_loadingView.Hide();
					BeginShutdown();
				}

				return;
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);
				initialized = false;
			}

			if (initialized)
			{
				TransitionTo(GameState.WaitingForPlayers);
			}
			else
			{
				await FailStartupAsync("World initialization failed");
			}
		}

		private async Awaitable FailStartupAsync(string reason)
		{
			if (State == GameState.ShuttingDown)
			{
				return;
			}

			UnityLogger.LogWarning(reason);
			_loadingView.Hide();
			BeginShutdown();

			if (_session != null)
			{
				await _session.ReturnToMenuAfterLoadFailureAsync(reason);
			}
		}

        public void Tick()
        {
            if (State == GameState.Playing) _loadingView.Hide();
            switch (State)
            {
				case GameState.WaitingForPlayers when IsArenaReady():
                    TransitionTo(GameState.Playing);
                    _loadingView.Hide();
                    break;

				case GameState.WaitingForPlayers when !_networkManager.IsServer &&
					Time.realtimeSinceStartupAsDouble >= _guestReadinessDeadline:
					string reason = _foodSpawner.IsReplicaReady
						? "Timed out waiting for the game world to become ready"
						: "Timed out waiting for the initial food snapshot";
					_ = FailStartupAsync(reason);
					break;

                case GameState.Playing when !IsSessionAlive():
                    TransitionTo(GameState.GameOver);
                    break;
            }
        }

        public void FinishGame()
        {
            if (State is GameState.WaitingForPlayers or GameState.Playing)
            {
                TransitionTo(GameState.GameOver);
            }
        }

        public void BeginShutdown()
        {
            TransitionTo(GameState.ShuttingDown);
        }

        public void Dispose()
        {
			OrbitClock.UseSoloTime(false);
            _loadingView.Hide();
            BeginShutdown();
        }

        private async Awaitable<bool> InitializeWorldAsync(CancellationToken cancellation)
        {
			if (!_networkManager.IsListening)
			{
				return false;
			}

			_foodSpawner.Initialize(_foodsPool, _networkManager);
			if (!_networkManager.IsServer)
			{
				_guestReadinessDeadline = Time.realtimeSinceStartupAsDouble + GuestReadinessTimeoutSeconds;

				return State == GameState.Initializing && _networkManager.IsListening;
			}

			return await _worldInitializer.InitializeAsync(CanInitializeWorld, cancellation);
		}

        private bool CanInitializeWorld() =>
			State == GameState.Initializing &&
            _networkManager.IsListening &&
            _networkManager.IsServer;

		private bool IsArenaReady()
        {
            if (!IsSessionAlive() || !_worldReadyState.IsReady || !_foodSpawner.IsReplicaReady)
            {
                return false;
            }

            return _networkManager.IsServer
                ? _networkManager.ConnectedClientsList.Count > 0
                : _networkManager.IsConnectedClient;
        }

        private bool IsSessionAlive()
        {
            return _networkManager.IsListening;
        }

        private void TransitionTo(GameState nextState)
        {
            if (State == nextState)
            {
                return;
            }

            if (!IsValidTransition(State, nextState))
            {
                throw new InvalidOperationException(
                    $"Invalid game-state transition: {State} -> {nextState}.");
            }

            GameState previousState = State;
            State = nextState;
            StateChanged?.Invoke(previousState, nextState);
        }

        private static bool IsValidTransition(GameState current, GameState next)
        {
            if (next == GameState.ShuttingDown)
            {
                return current != GameState.ShuttingDown;
            }

            return (current, next) switch
            {
                (GameState.None, GameState.Initializing) => true,
                (GameState.Initializing, GameState.WaitingForPlayers) => true,
                (GameState.WaitingForPlayers, GameState.Playing) => true,
                (GameState.WaitingForPlayers, GameState.GameOver) => true,
                (GameState.Playing, GameState.GameOver) => true,
                _ => false
            };
        }
    }
}