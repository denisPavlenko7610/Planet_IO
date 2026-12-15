using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace PlanetIO.Infrastructure.Networking
{
	internal sealed class RoomAdmission
	{
		private const int MaximumPlayerIdLength = 128;
		private const float ConnectingGraceSeconds = 15f;

		private readonly NetworkManager _networkManager;
		private readonly ConnectionApprovalHandler _handler;
		private readonly UgsSessionConnector _connector;
		private readonly Func<RoomConnectionSettings> _room;
		private readonly Dictionary<ulong, Approval> _approved = new();
		private readonly List<PendingRequest> _awaitingSession = new();

		public RoomAdmission(NetworkManager networkManager, UgsSessionConnector connector, Func<RoomConnectionSettings> room)
		{
			_networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
			_connector = connector ?? throw new ArgumentNullException(nameof(connector));
			_room = room ?? throw new ArgumentNullException(nameof(room));
			_handler = new ConnectionApprovalHandler(networkManager);
		}

		public void Reset()
		{
			_approved.Clear();
			foreach (PendingRequest pending in _awaitingSession)
			{
				ConnectionApprovalHandler.Reject(pending.Response, SessionFailureReasons.InvalidPayload);
			}

			_awaitingSession.Clear();
		}

		public void Forget(ulong clientId)
		{
			_approved.Remove(clientId);
		}

		public void Approve(
			NetworkManager.ConnectionApprovalRequest request,
			NetworkManager.ConnectionApprovalResponse response)
		{
			if (request.ClientNetworkId == NetworkManager.ServerClientId)
			{
				ConnectionApprovalHandler.Approve(response);

				return;
			}

			if (_connector.ActiveSession == null)
			{
				response.Approved = false;
				response.CreatePlayerObject = false;
				response.Pending = true;
				_awaitingSession.Add(new PendingRequest(request, response));

				return;
			}

			Admit(request, response, _connector.ActiveSession);
		}

		public void ResolvePending()
		{
			if (_awaitingSession.Count == 0)
			{
				return;
			}

			ISession session = _connector.ActiveSession;
			PendingRequest[] pending = _awaitingSession.ToArray();
			_awaitingSession.Clear();
			foreach (PendingRequest entry in pending)
			{
				if (session == null)
				{
					ConnectionApprovalHandler.Reject(entry.Response, SessionFailureReasons.InvalidPayload);

					continue;
				}

				Admit(entry.Request, entry.Response, session);
			}
		}

		private void Admit(
			NetworkManager.ConnectionApprovalRequest request,
			NetworkManager.ConnectionApprovalResponse response,
			ISession session)
		{
			RoomConnectionSettings room = _room();
			_handler.ApproveRoomConnection(request, response, room);
			if (!response.Approved)
			{
				return;
			}

			if (_networkManager.ConnectedClientsIds.Count + CountConnecting() >= room.MaxPlayers)
			{
				ConnectionApprovalHandler.Reject(response, SessionFailureReasons.RoomFull);

				return;
			}

			if (!ConnectionApprovalHandler.TryDeserializePayload(
					request.Payload, out ConnectionApprovalHandler.RoomConnectionPayload payload) ||
				string.IsNullOrEmpty(payload.PlayerId) ||
				payload.PlayerId.Length > MaximumPlayerIdLength ||
				payload.PlayerId == _connector.LocalIdentity ||
				!session.Players.Any(player => player.Id == payload.PlayerId) ||
				IsClaimed(payload.PlayerId))
			{
				ConnectionApprovalHandler.Reject(response, SessionFailureReasons.InvalidPayload);

				return;
			}

			_approved[request.ClientNetworkId] = new Approval(payload.PlayerId, Time.realtimeSinceStartup);
		}

		private bool IsClaimed(string playerId)
		{
			foreach (KeyValuePair<ulong, Approval> entry in _approved)
			{
				if (entry.Value.PlayerId == playerId && IsLive(entry.Key, entry.Value))
				{
					return true;
				}
			}

			return false;
		}

		private int CountConnecting()
		{
			int count = 0;
			foreach (KeyValuePair<ulong, Approval> entry in _approved)
			{
				if (!_networkManager.ConnectedClients.ContainsKey(entry.Key) && IsLive(entry.Key, entry.Value))
				{
					count++;
				}
			}

			return count;
		}

		private bool IsLive(ulong clientId, Approval approval)
		{
			return _networkManager.ConnectedClients.ContainsKey(clientId) ||
				Time.realtimeSinceStartup - approval.ApprovedAt < ConnectingGraceSeconds;
		}

		private readonly struct Approval
		{
			public Approval(string playerId, float approvedAt)
			{
				PlayerId = playerId;
				ApprovedAt = approvedAt;
			}

			public string PlayerId { get; }

			public float ApprovedAt { get; }
		}

		private readonly struct PendingRequest
		{
			public PendingRequest(
				NetworkManager.ConnectionApprovalRequest request,
				NetworkManager.ConnectionApprovalResponse response)
			{
				Request = request;
				Response = response;
			}

			public NetworkManager.ConnectionApprovalRequest Request { get; }

			public NetworkManager.ConnectionApprovalResponse Response { get; }
		}
	}
}
