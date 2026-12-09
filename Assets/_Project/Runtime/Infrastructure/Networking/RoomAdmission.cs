using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using Unity.Services.Multiplayer;

namespace PlanetIO.Infrastructure.Networking
{
	internal sealed class RoomAdmission
	{
		private const int MaximumPlayerIdLength = 128;

		private readonly NetworkManager _networkManager;
		private readonly ConnectionApprovalHandler _handler;
		private readonly UgsSessionConnector _connector;
		private readonly Func<RoomConnectionSettings> _room;
		private readonly Dictionary<ulong, string> _approved = new();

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
		}

		public void Forget(ulong clientId)
		{
			_approved.Remove(clientId);
		}

		public void Approve(
			NetworkManager.ConnectionApprovalRequest request,
			NetworkManager.ConnectionApprovalResponse response)
		{
			_handler.ApproveRoomConnection(request, response, _room());
			if (!response.Approved || request.ClientNetworkId == NetworkManager.ServerClientId)
			{
				return;
			}

			ISession session = _connector.ActiveSession;
			if (!ConnectionApprovalHandler.TryDeserializePayload(
					request.Payload, out ConnectionApprovalHandler.RoomConnectionPayload payload) ||
				string.IsNullOrEmpty(payload.PlayerId) ||
				payload.PlayerId.Length > MaximumPlayerIdLength ||
				payload.PlayerId == _connector.LocalIdentity ||
				(session != null && !session.Players.Any(player => player.Id == payload.PlayerId)) ||
				IsAlreadyConnected(payload.PlayerId))
			{
				ConnectionApprovalHandler.Reject(response, SessionFailureReasons.InvalidPayload);

				return;
			}

			_approved[request.ClientNetworkId] = payload.PlayerId;
		}

		private bool IsAlreadyConnected(string playerId)
		{
			return _approved.Any(player =>
				player.Value == playerId && _networkManager.ConnectedClients.ContainsKey(player.Key));
		}
	}
}
