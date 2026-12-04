using RD.Foundation;
using System;
using System.Collections.Generic;
using System.Linq;
using RD.Settings;
using VContainer;
using Unity.Netcode;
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

        private readonly NetworkManager _networkManager;
        private readonly ConnectionApprovalHandler _approvalHandler;
        private readonly ISceneFlow _sceneFlow;
        private readonly UgsSessionConnector _sessionConnector = new();
		private readonly Dictionary<ulong, string> _approvedPlayers = new();
        private NetworkSceneManager _networkSceneManager;
		private readonly IPlayerProfileService _playerProfileService;

		private AsyncOperation _sceneLoad;
		private bool _connectingOnline;
        private bool _subscribed;
        private bool _shutdownRequested;
        private ISettingsService _settings;

        [Inject]
        public void ConfigureSettings(ISettingsService settings) => _settings = settings;

        public NetworkSessionService(
            NetworkManager networkManager,
            IPlayerProfileService playerProfileService,
            ISceneFlow sceneFlow)
        {
            _networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
            _approvalHandler = new ConnectionApprovalHandler(networkManager);
			_playerProfileService = playerProfileService ?? throw new ArgumentNullException(nameof(playerProfileService));
            _sceneFlow = sceneFlow ?? throw new ArgumentNullException(nameof(sceneFlow));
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

        public void Start()
        {
            Subscribe();
        }

        public Awaitable<bool> StartHostAsync(int maxPlayers)
        {
            int playerLimit = RoomRules.ClampMaxPlayers(maxPlayers);
            return StartSessionAsync(NetworkSessionState.StartingHost, "Creating room...",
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

            return StartSessionAsync(NetworkSessionState.StartingClient, $"Connecting to {room.RoomCode}...",
                handler => _sessionConnector.JoinByCodeAsync(room.RoomCode, handler), room);
        }

        public Awaitable<bool> StartQuickPlayAsync()
        {
            return StartSessionAsync(NetworkSessionState.Searching, "Searching for a match...",
                handler => _sessionConnector.QuickPlayAsync(RoomRules.QuickPlayMaxPlayers, handler));
        }

        private async Awaitable<bool> StartSessionAsync(
            NetworkSessionState startingState,
            string startingStatus,
            Func<INetworkHandler, Awaitable<ISession>> connect,
            RoomConnectionSettings? requestedRoom = null)
        {
            if (!CanStartSession())
            {
                return false;
            }

            if (requestedRoom.HasValue)
            {
                CurrentRoom = requestedRoom.Value;
            }

            Mode = startingState == NetworkSessionState.StartingHost ? NetworkSessionMode.Host : NetworkSessionMode.Client;
            SetState(startingState, startingStatus);
            _sessionConnector.RequestedBotDifficulty = _settings?.Get(GameSettingKeys.BotDifficulty) ?? 1;
			NgoSessionNetworkHandler handler = new(_networkManager, PrepareConnection);

            try
            {
				_connectingOnline = true;
				ISession session = await connect(handler);
				_connectingOnline = false;

				if (_shutdownRequested)
				{
					return false;
				}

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

				if (!await WaitForListeningAsync("Room did not transition to Listening state"))
				{
					return false;
				}

				SetState(NetworkSessionState.StartingHost, $"Room created. Code: {CurrentRoom.RoomCode}");

				return await LoadGameAsync();
            }
			catch (OperationCanceledException)
			{
				_connectingOnline = false;
				if (!_shutdownRequested)
				{
					await AbortStartAsync("Session start was cancelled");
				}

				return false;
			}
			catch (Exception exception)
			{
				_connectingOnline = false;
				if (!_shutdownRequested)
				{
					UnityLogger.LogException(exception);
					await AbortStartAsync($"Session error: {exception.Message}");
				}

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

        public async Awaitable<bool> StartSinglePlayerAsync()
        {
            RoomConnectionSettings singlePlayerRoom = new("SOLO", 1);

            if (!CanStartSession())
            {
                return false;
            }

            CurrentRoom = singlePlayerRoom;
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

			if (!await WaitForListeningAsync(
				"Single player did not transition to Listening state",
				"Single player start was cancelled"))
			{
				return false;
			}

			return await LoadGameAsync();
        }

		private async Awaitable<bool> WaitForListeningAsync(string notListeningReason, string cancelledReason = null)
		{
			if (!await WaitOneFrameAsync())
			{
				await AbortStartAsync(cancelledReason ?? notListeningReason);
				return false;
			}

			if (!_networkManager.IsListening || !_networkManager.IsServer)
			{
				await AbortStartAsync(notListeningReason);
				return false;
			}

			return true;
		}

		private async Awaitable<bool> LoadGameAsync()
		{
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

		public Awaitable ShutdownAndReturnToMenuAsync() => ReturnToMenuAsync();

		public Awaitable ReturnToMenuAfterLoadFailureAsync(string reason) => ReturnToMenuAsync(SessionFailure.MatchLoadFailed, reason);

		private async Awaitable ReturnToMenuAsync(SessionFailure failure = SessionFailure.None, string reason = null)
		{
            if (_shutdownRequested)
            {
                return;
            }

            _shutdownRequested = true;
            SetState(NetworkSessionState.ShuttingDown, "Shutting down network session");

            try
            {
				await StopNetworkManagerAsync();
				while (_connectingOnline)
				{
					await Awaitable.NextFrameAsync();
				}

				await _sessionConnector.LeaveAsync(Mode == NetworkSessionMode.Host);
                ResetConnectionConfiguration();
                Mode = NetworkSessionMode.None;
                CurrentRoom = RoomConnectionSettings.Default;
                SetProgress(0f);

                await _sceneFlow.ChangeSceneAsync(SceneIds.Menu);
				if (failure == SessionFailure.None)
				{
					SetState(NetworkSessionState.Offline, "Ready to connect");
				}
				else
				{
					LastFailure = failure;
					SetState(NetworkSessionState.Failed, reason);
				}
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                _shutdownRequested = false;
            }
        }

        public void Dispose()
        {
            _shutdownRequested = true;
			_sceneLoad = null;
            _networkManager.ConnectionApprovalCallback = null;
            Unsubscribe();
        }

        private void UseLocalTransport()
        {
            if (_networkManager.NetworkConfig.NetworkTransport is UnityTransport transport)
            {
                transport.SetConnectionData(LocalAddress, LocalPort);
            }
        }

        private bool CanStartSession()
        {
			if (_shutdownRequested || _connectingOnline || _networkManager.IsListening || _networkManager.ShutdownInProgress)
			{
				return false;
			}

            _shutdownRequested = false;
            SetProgress(0f);
            return true;
        }

        private void FailStart(string reason)
        {
            Mode = NetworkSessionMode.None;
            CurrentRoom = RoomConnectionSettings.Default;
            ResetConnectionConfiguration();
            IsSceneEventInProgress = false;
            SetProgress(0f);
            SetState(NetworkSessionState.Failed, reason);
        }

        private async Awaitable AbortStartAsync(string reason)
        {
            await _sessionConnector.LeaveAsync();
            await StopNetworkManagerAsync();
            FailStart(reason);
        }

        private async Awaitable StopNetworkManagerAsync()
        {
			AsyncOperation sceneLoad = _sceneLoad;
			_sceneLoad = null;
            IsSceneEventInProgress = false;
            UnsubscribeSceneManager();

            if (_networkManager.IsListening)
            {
                _networkManager.Shutdown();
            }

			// Unity scene loads cannot be cancelled. Let the load settle before restoring the menu.
			while (_networkManager.ShutdownInProgress || (sceneLoad != null && !sceneLoad.isDone))
            {
                if (!await WaitOneFrameAsync())
                {
                    return;
                }
            }
        }

        private void ResetConnectionConfiguration()
        {
            _networkManager.ConnectionApprovalCallback = null;
            _networkManager.NetworkConfig.ConnectionData = Array.Empty<byte>();
			_approvedPlayers.Clear();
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

            if (clientId != _networkManager.LocalClientId || _shutdownRequested)
            {
                return;
            }

			HandleLocalDisconnect();
		}

		private void HandleLocalDisconnect()
		{
			if (_shutdownRequested)
			{
				return;
			}

			bool inMatch = State is NetworkSessionState.Loading or NetworkSessionState.InGame;
			string disconnectReason = _networkManager.DisconnectReason;
			LastFailure = inMatch && Mode == NetworkSessionMode.Client
				? SessionFailure.HostLeft
				: SessionFailureReasons.FromDisconnectReason(disconnectReason, Mode == NetworkSessionMode.Client);
            string reason = string.IsNullOrWhiteSpace(disconnectReason)
                ? "Connection to room closed"
                : disconnectReason;

            SetState(NetworkSessionState.Failed, reason);

			if (inMatch)
            {
				_ = ReturnToMenuAsync(LastFailure, $"Connection lost: {reason}");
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

		// InGame marks NGO scene completion. GameFlowService separately decides when the arena is ready.
		private void OnSceneEvent(SceneEvent sceneEvent)
		{
			if (_shutdownRequested)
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
					// Individual peer completion updates progress. NGO reports the end of the load separately.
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
                while (!operation.isDone && operation == _sceneLoad)
                {
                    float normalized = Mathf.Clamp01(operation.progress / ProgressTrackMax);
                    SetProgress(Mathf.Lerp(ProgressSceneLoading, ProgressTrackMax, normalized));
                    await Awaitable.NextFrameAsync();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void SetProgress(float progress)
        {
            LoadingProgress = Mathf.Clamp01(progress);
            LoadingProgressChanged?.Invoke(LoadingProgress);
        }

        private void SetState(NetworkSessionState state, string status)
        {
            if (state != NetworkSessionState.Failed)
            {
                LastFailure = SessionFailure.None;
            }
            else if (LastFailure == SessionFailure.None)
            {
                LastFailure = SessionFailure.ConnectionFailed;
            }

            State = state;
            Status = status;
            StateChanged?.Invoke(state, status);
        }

    }
}
