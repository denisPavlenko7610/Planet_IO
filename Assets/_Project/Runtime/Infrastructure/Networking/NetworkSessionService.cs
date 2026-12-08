using RD.Foundation;
using System;
using System.Collections.Generic;
using System.Linq;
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

		private const float ProgressSceneLoading = 0.04f;
		private const float ProgressSceneLoaded = 0.94f;
		private const float ProgressTrackMax = 0.9f;

		private const float ListeningTimeoutSeconds = 3f;
		private const float ShutdownTimeoutSeconds = 10f;
		private const float TeardownWaitTimeoutSeconds = 20f;

		private readonly NetworkManager _networkManager;
		private readonly ConnectionApprovalHandler _approvalHandler;
		private readonly ISceneFlow _sceneFlow;
		private readonly IPlayerProfileService _playerProfileService;
		private readonly ISettingsService _settings;
		private readonly UgsSessionConnector _sessionConnector = new();
		private readonly Dictionary<ulong, string> _approvedPlayers = new();

		private NetworkSceneManager _networkSceneManager;
		private AsyncOperation _sceneLoad;
		private CancellationTokenSource _attemptCancellation;
		private int _attemptId;
		private bool _subscribed;
		private bool _disposed;

		public NetworkSessionService(
			NetworkManager networkManager,
			IPlayerProfileService playerProfileService,
			ISceneFlow sceneFlow,
			ISettingsService settings)
		{
			_networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
			_approvalHandler = new ConnectionApprovalHandler(networkManager);
			_playerProfileService = playerProfileService ?? throw new ArgumentNullException(nameof(playerProfileService));
			_sceneFlow = sceneFlow ?? throw new ArgumentNullException(nameof(sceneFlow));
			_settings = settings ?? throw new ArgumentNullException(nameof(settings));
		}

		public event Action<float> LoadingProgressChanged;
		public event Action<NetworkSessionState, string> StateChanged;

		public NetworkSessionState State { get; private set; } = NetworkSessionState.Offline;
		public SessionFailure LastFailure { get; private set; }
		public NetworkSessionMode Mode { get; private set; } = NetworkSessionMode.None;
		public RoomConnectionSettings CurrentRoom { get; private set; } = RoomConnectionSettings.Default;
		public string Status { get; private set; } = "Ready to connect";
		public float LoadingProgress { get; private set; }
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
			InvalidateAttempt();
			_sceneLoad = null;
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
				_approvedPlayers.Clear();
				_networkManager.ConnectionApprovalCallback = ApproveRoomConnection;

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

			InvalidateAttempt();
			_attemptCancellation = new CancellationTokenSource();
			attempt = _attemptId;
			cancellation = _attemptCancellation.Token;
			LastFailure = SessionFailure.None;
			SetProgress(0f);

			return true;
		}

		private void InvalidateAttempt()
		{
			_attemptId++;

			if (_attemptCancellation == null)
			{
				return;
			}

			_attemptCancellation.Cancel();
			_attemptCancellation.Dispose();
			_attemptCancellation = null;
		}

		private bool IsCurrent(int attempt) => !_disposed && attempt == _attemptId;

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

			InvalidateAttempt();
			SetState(NetworkSessionState.ShuttingDown, "Shutting down network session");

			try
			{
				await StopNetworkManagerAsync();
				await _sessionConnector.LeaveAsync(Mode == NetworkSessionMode.Host);
				ResetConnectionConfiguration();
				Mode = NetworkSessionMode.None;
				CurrentRoom = RoomConnectionSettings.Default;
				SetProgress(0f);

				await _sceneFlow.ChangeSceneAsync(SceneIds.Menu);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);

				if (failure == SessionFailure.None)
				{
					failure = SessionFailure.ConnectionFailed;
					reason = $"Failed to leave the session cleanly: {exception.Message}";
				}
			}

			if (_disposed)
			{
				return;
			}

			Mode = NetworkSessionMode.None;
			CurrentRoom = RoomConnectionSettings.Default;

			if (failure == SessionFailure.None)
			{
				SetState(NetworkSessionState.Offline, "Ready to connect");

				return;
			}

			Fail(failure, reason);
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
			SetProgress(0f);
			Fail(failure, reason);
		}

		private async Awaitable AbortStartAsync(string reason, int attempt, SessionFailure failure = SessionFailure.ConnectionFailed)
		{
			if (!IsCurrent(attempt))
			{
				return;
			}

			InvalidateAttempt();
			int abortAttempt = _attemptId;

			await _sessionConnector.LeaveAsync();
			await StopNetworkManagerAsync();

			if (!IsCurrent(abortAttempt) || IsTearingDown)
			{
				return;
			}

			FailStart(reason, failure);
		}

		private async Awaitable StopNetworkManagerAsync()
		{
			AsyncOperation sceneLoad = _sceneLoad;
			_sceneLoad = null;
			IsSceneEventInProgress = false;
			UnsubscribeSceneManager();

			if (_networkManager.IsListening && !_networkManager.ShutdownInProgress)
			{
				_networkManager.Shutdown();
			}

			await WaitWhileAsync(
				() => _networkManager.ShutdownInProgress || (sceneLoad != null && !sceneLoad.isDone),
				ShutdownTimeoutSeconds);

			if (_networkManager.ShutdownInProgress || (sceneLoad != null && !sceneLoad.isDone))
			{
				UnityLogger.LogWarning("Network shutdown did not finish in time; continuing teardown.");
			}
		}

		private void ResetConnectionConfiguration()
		{
			_networkManager.ConnectionApprovalCallback = null;
			_networkManager.NetworkConfig.ConnectionData = Array.Empty<byte>();
			_approvedPlayers.Clear();
		}

		private static async Awaitable WaitWhileAsync(Func<bool> condition, float timeoutSeconds)
		{
			float deadline = Time.realtimeSinceStartup + timeoutSeconds;

			while (condition() && Time.realtimeSinceStartup < deadline)
			{
				if (!await WaitOneFrameAsync())
				{
					return;
				}
			}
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
			if (clientId == _networkManager.LocalClientId && !_networkManager.IsServer && State is not (NetworkSessionState.Loading or NetworkSessionState.InGame))
			{
				SetState(NetworkSessionState.Connecting, $"Room {CurrentRoom.RoomCode} accepted connection");
			}
		}

		private void OnClientDisconnected(ulong clientId)
		{
			_approvedPlayers.Remove(clientId);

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

			if (_attemptCancellation != null)
			{
				_ = AbortStartAsync(reason, _attemptId, failure);
			}
		}

		private void ApproveRoomConnection(
			NetworkManager.ConnectionApprovalRequest request,
			NetworkManager.ConnectionApprovalResponse response)
		{
			_approvalHandler.ApproveRoomConnection(request, response, CurrentRoom);
			if (!response.Approved || request.ClientNetworkId == NetworkManager.ServerClientId)
			{
				return;
			}

			ISession session = _sessionConnector.ActiveSession;
			if (!ConnectionApprovalHandler.TryDeserializePayload(
					request.Payload, out ConnectionApprovalHandler.RoomConnectionPayload payload) ||
				string.IsNullOrEmpty(payload.PlayerId) ||
				payload.PlayerId.Length > 128 ||
				payload.PlayerId == _sessionConnector.LocalIdentity ||
				(session != null && !session.Players.Any(player => player.Id == payload.PlayerId)) ||
				_approvedPlayers.Any(player =>
					player.Value == payload.PlayerId && _networkManager.ConnectedClients.ContainsKey(player.Key)))
			{
				ConnectionApprovalHandler.Reject(response, SessionFailureReasons.InvalidPayload);

				return;
			}

			_approvedPlayers[request.ClientNetworkId] = payload.PlayerId;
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
					SetProgress(Mathf.Max(LoadingProgress, ProgressSceneLoaded));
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
			_sceneLoad = sceneEvent.AsyncOperation;
			SetProgress(ProgressSceneLoading);
			SetState(NetworkSessionState.Loading, $"Loading {sceneEvent.SceneName}");
			_ = TrackAsyncOperationAsync(_sceneLoad);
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
			SetProgress(1f);
		}

		private async Awaitable TrackAsyncOperationAsync(AsyncOperation operation)
		{
			if (operation == null)
			{
				return;
			}

			try
			{
				while (!operation.isDone && operation == _sceneLoad && !IsTearingDown)
				{
					float normalized = Mathf.Clamp01(operation.progress / ProgressTrackMax);
					SetProgress(Mathf.Lerp(ProgressSceneLoading, ProgressTrackMax, normalized));
					await Awaitable.NextFrameAsync();
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);
			}
		}

		private void SetProgress(float progress)
		{
			LoadingProgress = Mathf.Clamp01(progress);
			LoadingProgressChanged?.Invoke(LoadingProgress);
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
