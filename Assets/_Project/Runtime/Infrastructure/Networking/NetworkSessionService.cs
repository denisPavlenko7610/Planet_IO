using RD.Foundation;
using System;
using System.Threading;
using RD.Settings;
using Unity.Netcode;
#if UNITY_WEBGL && !UNITY_EDITOR
using Unity.Netcode.Transports.SinglePlayer;
#endif
using Unity.Netcode.Transports.UTP;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using RD.SceneFlow;
using VContainer.Unity;

namespace PlanetIO.Infrastructure.Networking
{
	public sealed class NetworkSessionService : INetworkSessionService, IStartable, IDisposable
	{
		private const string LocalAddress = "127.0.0.1";
		private const ushort LocalPort = 7777;

		private const float ListeningTimeoutSeconds = 3f;
		private const float ShutdownTimeoutSeconds = 10f;
		private const float TeardownWaitTimeoutSeconds = 20f;

		private enum WaitOutcome
		{
			Completed,
			TimedOut,
			Cancelled
		}

		private readonly NetworkManager _networkManager;
		private readonly ISceneFlow _sceneFlow;
		private readonly IPlayerProfileService _playerProfileService;
		private readonly ISettingsService _settings;
		private readonly UgsSessionConnector _sessionConnector = new();
		private readonly RoomAdmission _admission;
		private readonly SceneLoadProgress _sceneProgress;

		private NetworkSceneManager _networkSceneManager;
		private readonly SessionAttempts _attempts = new();
		private bool _subscribed;
		private bool _disposed;

		public NetworkSessionService(
			NetworkManager networkManager,
			IPlayerProfileService playerProfileService,
			ISceneFlow sceneFlow,
			ISettingsService settings)
		{
			_networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
			_playerProfileService = playerProfileService ?? throw new ArgumentNullException(nameof(playerProfileService));
			_sceneFlow = sceneFlow ?? throw new ArgumentNullException(nameof(sceneFlow));
			_settings = settings ?? throw new ArgumentNullException(nameof(settings));
			_admission = new RoomAdmission(networkManager, _sessionConnector, () => CurrentRoom);
			_sceneProgress = new SceneLoadProgress(() => IsTearingDown);
			_sceneProgress.Changed += OnSceneProgressChanged;
		}

		public event Action<float> LoadingProgressChanged;
		public event Action<NetworkSessionState, string> StateChanged;

		public NetworkSessionState State { get; private set; } = NetworkSessionState.Offline;
		public SessionFailure LastFailure { get; private set; }
		public NetworkSessionMode Mode { get; private set; } = NetworkSessionMode.None;
		public RoomConnectionSettings CurrentRoom { get; private set; } = RoomConnectionSettings.Default;
		public string Status { get; private set; } = "Ready to connect";
		public float LoadingProgress => _sceneProgress.Value;
		public bool IsServer => _networkManager != null && _networkManager.IsServer;
		public bool IsSceneEventInProgress { get; private set; }

		private bool IsTearingDown => _disposed || State == NetworkSessionState.ShuttingDown;

		public void Start()
		{
			Subscribe();
		}

		public Awaitable<bool> StartHostAsync(int maxPlayers)
		{
			int playerLimit = RoomRules.ClampMaxPlayers(maxPlayers);

			return StartOnlineSessionAsync(NetworkSessionState.StartingHost, "Creating room...",
				handler => _sessionConnector.CreatePrivateRoomAsync(playerLimit, handler));
		}

		public Awaitable<bool> StartClientAsync(string roomCode)
		{
			if (!RoomRules.TryCreateConnectionSettings(roomCode, out RoomConnectionSettings room, out string validationError))
			{
				if (CanStartSession())
				{
					FailStart(validationError);
				}

				return CompletedFalse();
			}

			return StartOnlineSessionAsync(NetworkSessionState.StartingClient, $"Connecting to {room.RoomCode}...",
				handler => _sessionConnector.JoinByCodeAsync(room.RoomCode, handler), room);
		}

		public Awaitable<bool> StartQuickPlayAsync()
		{
			return StartOnlineSessionAsync(NetworkSessionState.Searching, "Searching for a match...",
				handler => _sessionConnector.QuickPlayAsync(RoomRules.QuickPlayMaxPlayers, handler));
		}

		public async Awaitable<bool> StartSinglePlayerAsync()
		{
			if (!TryBeginAttempt(out int attempt, out _))
			{
				return false;
			}

			try
			{
				CurrentRoom = new RoomConnectionSettings("SOLO", 1);
				Mode = NetworkSessionMode.SinglePlayer;
				UseLocalTransport();
				SetState(NetworkSessionState.StartingSinglePlayer, "Starting single player");
				_networkManager.ConnectionApprovalCallback = ConnectionApprovalHandler.ApproveSinglePlayerConnection;

				if (!_networkManager.StartHost())
				{
					FailStart("Failed to start single player");

					return false;
				}

				SubscribeSceneManager();

				if (!await WaitForListeningAsync(attempt, "Single player did not transition to Listening state"))
				{
					return false;
				}

				return await LoadGameAsync(attempt);
			}
			catch (OperationCanceledException)
			{
				await AbortStartAsync("Single player start was cancelled", attempt);

				return false;
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);
				await AbortStartAsync($"Session error: {exception.Message}", attempt);

				return false;
			}
		}

		public Awaitable ShutdownAndReturnToMenuAsync() => ReturnToMenuAsync();

		public Awaitable ReturnToMenuAfterLoadFailureAsync(string reason) => ReturnToMenuAsync(SessionFailure.MatchLoadFailed, reason);

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_attempts.Invalidate();
			_sceneProgress.Detach();
			_sceneProgress.Changed -= OnSceneProgressChanged;
			_networkManager.ConnectionApprovalCallback = null;
			Unsubscribe();
		}

		private async Awaitable<bool> StartOnlineSessionAsync(
			NetworkSessionState startingState,
			string startingStatus,
			Func<INetworkHandler, Awaitable<ISession>> connect,
			RoomConnectionSettings? requestedRoom = null)
		{
			if (!TryBeginAttempt(out int attempt, out CancellationToken cancellation))
			{
				return false;
			}

			if (requestedRoom.HasValue)
			{
				CurrentRoom = requestedRoom.Value;
			}

			Mode = startingState == NetworkSessionState.StartingHost ? NetworkSessionMode.Host : NetworkSessionMode.Client;
			SetState(startingState, startingStatus);
			_sessionConnector.RequestedBotDifficulty = _settings.Get(GameSettingKeys.BotDifficulty);
			NgoSessionNetworkHandler handler = new(_networkManager, PrepareConnection, cancellation);

			try
			{
				ISession session = await connect(handler);

				if (!IsCurrent(attempt))
				{
					await _sessionConnector.LeaveAsync(session, handler.IsHost);

					return false;
				}

				_sessionConnector.Adopt(session);
				_admission.ResolvePending();
				Mode = handler.IsHost ? NetworkSessionMode.Host : NetworkSessionMode.Client;
				CurrentRoom = new RoomConnectionSettings(session.Code ?? string.Empty, session.MaxPlayers,
					UgsSessionConnector.ReadDifficulty(session.Properties));
				SubscribeSceneManager();

				if (!handler.IsHost)
				{
					if (State is not (NetworkSessionState.Loading or NetworkSessionState.InGame))
					{
						SetState(NetworkSessionState.Connecting, $"Joined room {CurrentRoom.RoomCode}");
					}

					return true;
				}

				if (!await WaitForListeningAsync(attempt, "Room did not transition to Listening state"))
				{
					return false;
				}

				SetState(NetworkSessionState.StartingHost, $"Room created. Code: {CurrentRoom.RoomCode}");

				return await LoadGameAsync(attempt);
			}
			catch (OperationCanceledException)
			{
				await AbortStartAsync("Session start was cancelled", attempt);

				return false;
			}
			catch (Exception exception)
			{
				if (IsCurrent(attempt))
				{
					UnityLogger.LogException(exception);
				}

				await AbortStartAsync($"Session error: {exception.Message}", attempt);

				return false;
			}
		}

		private void PrepareConnection(bool isHost)
		{
			if (isHost)
			{
				_admission.Reset();
				_networkManager.ConnectionApprovalCallback = _admission.Approve;

				return;
			}

			_networkManager.ConnectionApprovalCallback = null;
			ConnectionApprovalHandler.RoomConnectionPayload payload = new()
			{
				PlayerId = _sessionConnector.LocalIdentity,
				Protocol = RoomRules.ProtocolVersion,
				Nickname = _playerProfileService.Nickname
			};
			_networkManager.NetworkConfig.ConnectionData = ConnectionApprovalHandler.SerializePayload(payload);
		}

		private static async Awaitable<bool> CompletedFalse()
		{
			await Awaitable.NextFrameAsync();

			return false;
		}

		private bool TryBeginAttempt(out int attempt, out CancellationToken cancellation)
		{
			attempt = 0;
			cancellation = default;

			if (!CanStartSession())
			{
				return false;
			}

			attempt = _attempts.Begin(out cancellation);
			LastFailure = SessionFailure.None;
			_sceneProgress.Set(0f);

			return true;
		}

		private bool IsCurrent(int attempt) => !_disposed && _attempts.IsCurrent(attempt);

		private bool CanStartSession()
		{
			return !_disposed &&
				(State is NetworkSessionState.Offline or NetworkSessionState.Failed) &&
				!_networkManager.IsListening &&
				!_networkManager.ShutdownInProgress;
		}

		private async Awaitable<bool> WaitForListeningAsync(int attempt, string notListeningReason)
		{
			float deadline = Time.realtimeSinceStartup + ListeningTimeoutSeconds;

			while (true)
			{
				if (!await WaitOneFrameAsync())
				{
					await AbortStartAsync("Session start was cancelled", attempt);

					return false;
				}

				if (!IsCurrent(attempt))
				{
					return false;
				}

				if (_networkManager.IsListening && _networkManager.IsServer)
				{
					return true;
				}

				if (Time.realtimeSinceStartup >= deadline)
				{
					await AbortStartAsync(notListeningReason, attempt);

					return false;
				}
			}
		}

		private async Awaitable<bool> LoadGameAsync(int attempt)
		{
			if (!IsCurrent(attempt))
			{
				return false;
			}

			if (!_networkManager.IsServer || _networkSceneManager == null)
			{
				await ReturnToMenuAfterLoadFailureAsync("NetworkSceneManager is not ready yet");

				return false;
			}

			SceneEventProgressStatus result = _networkSceneManager.LoadScene(SceneNames.Game, LoadSceneMode.Single);
			if (result == SceneEventProgressStatus.Started)
			{
				return true;
			}

			await ReturnToMenuAfterLoadFailureAsync($"Failed to load scene {SceneNames.Game}: {result}");

			return false;
		}

		private async Awaitable ReturnToMenuAsync(SessionFailure failure = SessionFailure.None, string reason = null)
		{
			if (_disposed)
			{
				return;
			}

			if (State == NetworkSessionState.ShuttingDown)
			{
				await WaitWhileAsync(() => State == NetworkSessionState.ShuttingDown && !_disposed, TeardownWaitTimeoutSeconds);

				return;
			}

			await TeardownAsync(failure, reason, true);
		}

		private async Awaitable TeardownAsync(SessionFailure failure, string reason, bool returnToMenu)
		{
			bool closeRoom = Mode == NetworkSessionMode.Host;
			_attempts.Invalidate();
			SetState(NetworkSessionState.ShuttingDown, "Shutting down network session");

			bool networkStopped = await TryStopNetworkManagerAsync();
			await TryLeaveSessionAsync(closeRoom);
			ResetConnectionConfiguration();
			Mode = NetworkSessionMode.None;
			CurrentRoom = RoomConnectionSettings.Default;
			IsSceneEventInProgress = false;
			_sceneProgress.Set(0f);
			bool sceneChanged = !returnToMenu || await TryReturnToMenuSceneAsync();

			if (_disposed)
			{
				return;
			}

			if (failure == SessionFailure.None && !networkStopped)
			{
				failure = SessionFailure.ConnectionFailed;
				reason = "The network session did not stop in time.";
			}

			if (failure == SessionFailure.None && !sceneChanged)
			{
				failure = SessionFailure.ConnectionFailed;
				reason = "Could not return to the menu.";
			}

			if (failure == SessionFailure.None)
			{
				SetState(NetworkSessionState.Offline, "Ready to connect");

				return;
			}

			Fail(failure, reason);
		}

		private async Awaitable<bool> TryStopNetworkManagerAsync()
		{
			try
			{
				return await StopNetworkManagerAsync() == WaitOutcome.Completed;
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);

				return false;
			}
		}

		private async Awaitable TryLeaveSessionAsync(bool closeRoom)
		{
			try
			{
				await _sessionConnector.LeaveAsync(closeRoom);
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);
			}
		}

		private async Awaitable<bool> TryReturnToMenuSceneAsync()
		{
			try
			{
				await _sceneFlow.ChangeSceneAsync(SceneIds.Menu);

				return true;
			}
			catch (OperationCanceledException)
			{
				return false;
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);

				return false;
			}
		}

		private void UseLocalTransport()
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			if (!_networkManager.TryGetComponent(out SinglePlayerTransport transport))
			{
				transport = _networkManager.gameObject.AddComponent<SinglePlayerTransport>();
			}

			_networkManager.NetworkConfig.NetworkTransport = transport;
#else
			if (_networkManager.NetworkConfig.NetworkTransport is UnityTransport transport)
			{
				transport.SetConnectionData(LocalAddress, LocalPort);
			}
#endif
		}

		private void FailStart(string reason, SessionFailure failure = SessionFailure.ConnectionFailed)
		{
			Mode = NetworkSessionMode.None;
			CurrentRoom = RoomConnectionSettings.Default;
			ResetConnectionConfiguration();
			IsSceneEventInProgress = false;
			_sceneProgress.Set(0f);
			Fail(failure, reason);
		}

		private async Awaitable AbortStartAsync(string reason, int attempt, SessionFailure failure = SessionFailure.ConnectionFailed)
		{
			if (!IsCurrent(attempt) || IsTearingDown)
			{
				return;
			}

			await TeardownAsync(failure, reason, false);
		}

		private async Awaitable<WaitOutcome> StopNetworkManagerAsync()
		{
			AsyncOperation sceneLoad = _sceneProgress.Detach();
			IsSceneEventInProgress = false;
			UnsubscribeSceneManager();

			if (_networkManager.IsListening && !_networkManager.ShutdownInProgress)
			{
				_networkManager.Shutdown();
			}

			WaitOutcome outcome = await WaitWhileAsync(
				() => _networkManager.ShutdownInProgress || (sceneLoad != null && !sceneLoad.isDone),
				ShutdownTimeoutSeconds);

			if (outcome == WaitOutcome.TimedOut)
			{
				UnityLogger.LogWarning("Network shutdown did not finish in time; the session ends as failed.");
			}

			return outcome;
		}

		private void ResetConnectionConfiguration()
		{
			_networkManager.ConnectionApprovalCallback = null;
			_networkManager.NetworkConfig.ConnectionData = Array.Empty<byte>();
			_admission.Reset();
		}

		private static async Awaitable<WaitOutcome> WaitWhileAsync(Func<bool> condition, float timeoutSeconds)
		{
			float deadline = Time.realtimeSinceStartup + timeoutSeconds;

			while (condition())
			{
				if (Time.realtimeSinceStartup >= deadline)
				{
					return WaitOutcome.TimedOut;
				}

				if (!await WaitOneFrameAsync())
				{
					return WaitOutcome.Cancelled;
				}
			}

			return WaitOutcome.Completed;
		}

		private static async Awaitable<bool> WaitOneFrameAsync()
		{
			try
			{
				await Awaitable.NextFrameAsync();

				return true;
			}
			catch (OperationCanceledException)
			{
				return false;
			}
		}

		private void Subscribe()
		{
			if (_subscribed)
			{
				return;
			}

			_networkManager.OnClientConnectedCallback += OnClientConnected;
			_networkManager.OnClientStarted += SubscribeSceneManager;
			_networkManager.OnClientDisconnectCallback += OnClientDisconnected;
			_networkManager.OnClientStopped += OnSessionStopped;
			_networkManager.OnServerStopped += OnSessionStopped;

			_subscribed = true;
			SubscribeSceneManager();
		}

		private void Unsubscribe()
		{
			if (!_subscribed)
			{
				return;
			}

			_networkManager.OnClientConnectedCallback -= OnClientConnected;
			_networkManager.OnClientStarted -= SubscribeSceneManager;
			_networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
			_networkManager.OnClientStopped -= OnSessionStopped;
			_networkManager.OnServerStopped -= OnSessionStopped;

			UnsubscribeSceneManager();
			_subscribed = false;
		}

		private void SubscribeSceneManager()
		{
			NetworkSceneManager sceneManager = _networkManager.SceneManager;
			if (sceneManager == null || sceneManager == _networkSceneManager)
			{
				return;
			}

			if (_networkSceneManager != null)
			{
				_networkSceneManager.OnSceneEvent -= OnSceneEvent;
			}

			_networkSceneManager = sceneManager;
			_networkSceneManager.OnSceneEvent += OnSceneEvent;
		}

		private void UnsubscribeSceneManager()
		{
			if (_networkSceneManager == null)
			{
				return;
			}

			_networkSceneManager.OnSceneEvent -= OnSceneEvent;
			_networkSceneManager = null;
		}

		private void OnClientConnected(ulong clientId)
		{
			if (IsTearingDown)
			{
				return;
			}

			if (clientId == _networkManager.LocalClientId && !_networkManager.IsServer && State is not (NetworkSessionState.Loading or NetworkSessionState.InGame))
			{
				SetState(NetworkSessionState.Connecting, $"Room {CurrentRoom.RoomCode} accepted connection");
			}
		}

		private void OnClientDisconnected(ulong clientId)
		{
			_admission.Forget(clientId);

			if (clientId != _networkManager.LocalClientId || IsTearingDown)
			{
				return;
			}

			HandleLocalDisconnect();
		}

		private void HandleLocalDisconnect()
		{
			if (IsTearingDown)
			{
				return;
			}

			bool inMatch = State is NetworkSessionState.Loading or NetworkSessionState.InGame;
			string disconnectReason = _networkManager.DisconnectReason;
			SessionFailure failure = inMatch && Mode == NetworkSessionMode.Client
				? SessionFailure.HostLeft
				: SessionFailureReasons.FromDisconnectReason(disconnectReason, Mode == NetworkSessionMode.Client);
			string reason = string.IsNullOrWhiteSpace(disconnectReason)
				? "Connection to room closed"
				: disconnectReason;

			if (inMatch)
			{
				_ = ReturnToMenuAsync(failure, $"Connection lost: {reason}");

				return;
			}

			if (_attempts.HasActive)
			{
				_ = AbortStartAsync(reason, _attempts.CurrentId, failure);
			}
		}

		private void OnSessionStopped(bool _)
		{
			IsSceneEventInProgress = false;

			if (Mode == NetworkSessionMode.Client && State is (NetworkSessionState.Loading or NetworkSessionState.InGame))
			{
				HandleLocalDisconnect();
			}
		}

		private void OnSceneEvent(SceneEvent sceneEvent)
		{
			if (IsTearingDown)
			{
				return;
			}

			switch (sceneEvent.SceneEventType)
			{
				case SceneEventType.Synchronize when !_networkManager.IsServer &&
					sceneEvent.ClientId == _networkManager.LocalClientId:
					IsSceneEventInProgress = true;
					SetState(NetworkSessionState.Loading, "Synchronizing game scene");
					break;

				case SceneEventType.SynchronizeComplete when !_networkManager.IsServer &&
					sceneEvent.ClientId == _networkManager.LocalClientId:
					CompleteGuestSynchronization();
					break;

				case SceneEventType.Load when sceneEvent.SceneName == SceneNames.Game:
					BeginGameSceneLoad(sceneEvent);
					break;

				case SceneEventType.LoadComplete when sceneEvent.SceneName == SceneNames.Game:
					_sceneProgress.MarkLoaded();
					break;

				case SceneEventType.LoadEventCompleted when sceneEvent.SceneName == SceneNames.Game:
					CompleteSceneEvent();
					SetState(NetworkSessionState.InGame, $"Room {CurrentRoom.RoomCode}: game loaded");
					break;
			}
		}

		private void BeginGameSceneLoad(SceneEvent sceneEvent)
		{
			IsSceneEventInProgress = true;
			_sceneProgress.Begin(sceneEvent.AsyncOperation);
			SetState(NetworkSessionState.Loading, $"Loading {sceneEvent.SceneName}");
		}

		private void CompleteGuestSynchronization()
		{
			CompleteSceneEvent();

			if (SceneManager.GetActiveScene().name == SceneNames.Game)
			{
				SetState(NetworkSessionState.InGame, $"Room {CurrentRoom.RoomCode}: game synchronized");
			}
		}

		private void CompleteSceneEvent()
		{
			IsSceneEventInProgress = false;
			_sceneProgress.Complete();
		}

		private void OnSceneProgressChanged(float progress)
		{
			LoadingProgressChanged?.Invoke(progress);
		}

		private void Fail(SessionFailure failure, string reason)
		{
			LastFailure = failure == SessionFailure.None ? SessionFailure.ConnectionFailed : failure;
			SetState(NetworkSessionState.Failed, reason);
		}

		private void SetState(NetworkSessionState state, string status)
		{
			State = state;
			Status = status;
			StateChanged?.Invoke(state, status);
		}
	}
}
