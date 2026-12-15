using RD.Foundation;
using System;
using System.Threading;
using Unity.Netcode;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO
{
	public sealed class GameFlowService : IGameStateService, IAsyncStartable, ITickable, IDisposable
	{
		private const double ReadinessTimeoutSeconds = 15d;

		private readonly FoodSpawner _foodSpawner;
		private readonly FoodPool _foodsPool;
		private readonly NetworkManager _networkManager;
		private readonly NetworkWorldReadyState _worldReadyState;
		private readonly MatchWorldInitializer _worldInitializer;
		private readonly IPlayerRegistry _players;
		private readonly IGameLoadingView _loadingView;
		private readonly INetworkSessionService _session;

		private double _readinessDeadline = double.PositiveInfinity;

		public GameFlowService(
			FoodSpawner foodSpawner,
			FoodPool foodsPool,
			NetworkManager networkManager,
			NetworkWorldReadyState worldReadyState,
			MatchWorldInitializer worldInitializer,
			IPlayerRegistry players,
			IGameLoadingView loadingView,
			INetworkSessionService session)
		{
			_foodSpawner = foodSpawner ?? throw new ArgumentNullException(nameof(foodSpawner));
			_foodsPool = foodsPool ?? throw new ArgumentNullException(nameof(foodsPool));
			_networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
			_worldReadyState = worldReadyState ?? throw new ArgumentNullException(nameof(worldReadyState));
			_worldInitializer = worldInitializer ?? throw new ArgumentNullException(nameof(worldInitializer));
			_players = players ?? throw new ArgumentNullException(nameof(players));
			_loadingView = loadingView ?? throw new ArgumentNullException(nameof(loadingView));
			_session = session ?? throw new ArgumentNullException(nameof(session));
		}

		public event Action<GameState, GameState> StateChanged;

		public GameState State { get; private set; } = GameState.None;
		public bool IsGameplayActive => State == GameState.Playing;

		public async Awaitable StartAsync(CancellationToken cancellation = default)
		{
			OrbitClock.UseSoloTime(_session.Mode == NetworkSessionMode.SinglePlayer);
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

			if (State != GameState.Initializing)
			{
				return;
			}

			if (!initialized)
			{
				await FailStartupAsync("World initialization failed");

				return;
			}

			_readinessDeadline = Time.realtimeSinceStartupAsDouble + ReadinessTimeoutSeconds;
			TransitionTo(GameState.WaitingForPlayers);
		}

		public void Tick()
		{
			switch (State)
			{
				case GameState.WaitingForPlayers when !IsSessionAlive():
					TransitionTo(GameState.GameOver);
					_loadingView.Hide();
					break;

				case GameState.WaitingForPlayers when IsArenaReady():
					TransitionTo(GameState.Playing);
					_loadingView.Hide();
					break;

				case GameState.WaitingForPlayers when Time.realtimeSinceStartupAsDouble >= _readinessDeadline:
					_ = FailStartupAsync(DescribeReadinessTimeout());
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

		private async Awaitable FailStartupAsync(string reason)
		{
			if (State == GameState.ShuttingDown)
			{
				return;
			}

			UnityLogger.LogWarning(reason);
			_loadingView.Hide();
			BeginShutdown();

			try
			{
				await _session.ReturnToMenuAfterLoadFailureAsync(reason);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);
			}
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
			if (!_worldReadyState.IsReady || !_foodSpawner.IsReplicaReady || _players.LocalPlayer == null)
			{
				return false;
			}

			return _networkManager.IsServer || _networkManager.IsConnectedClient;
		}

		private string DescribeReadinessTimeout()
		{
			if (!_foodSpawner.IsReplicaReady)
			{
				return "Timed out waiting for the initial food snapshot";
			}

			if (!_worldReadyState.IsReady)
			{
				return "Timed out waiting for the game world to become ready";
			}

			return "Timed out waiting for the local player";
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
			_foodSpawner.SetSimulationActive(nextState == GameState.Playing);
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
