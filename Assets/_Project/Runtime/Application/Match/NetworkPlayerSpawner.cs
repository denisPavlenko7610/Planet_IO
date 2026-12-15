using System;
using RD.Foundation;
using Unity.Netcode;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using Object = UnityEngine.Object;

namespace PlanetIO
{
	public sealed class NetworkPlayerSpawner : IStartable, IDisposable
	{
		private const float SpawnRadius = 6f;
		private const float SpawnRadiusStep = 2.5f;
		private const float SpawnClearance = 2.5f;
		private const float GoldenAngle = 137.50776f;
		private const int MaximumSpawnAttempts = 24;
		private const int BlockerBufferSize = 8;

		private readonly NetworkManager _networkManager;
		private readonly NetworkObject _playerPrefab;
		private readonly LayerMask _spawnBlockingLayers;
		private readonly IObjectResolver _resolver;
		private readonly Collider2D[] _blockerBuffer = new Collider2D[BlockerBufferSize];

		public NetworkPlayerSpawner(
			NetworkManager networkManager,
			NetworkObject playerPrefab,
			LayerMask spawnBlockingLayers,
			IObjectResolver resolver
		)
		{
			_networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
			_playerPrefab = playerPrefab ? playerPrefab : throw new ArgumentNullException(nameof(playerPrefab));
			_spawnBlockingLayers = spawnBlockingLayers;
			_resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
		}

		public void Start()
		{
			if (!_networkManager.IsServer)
			{
				return;
			}

			_networkManager.OnClientConnectedCallback += SpawnPlayer;

			foreach (NetworkClient client in _networkManager.ConnectedClientsList)
			{
				SpawnPlayer(client.ClientId);
			}
		}

		public void Dispose()
		{
			if (_networkManager != null)
			{
				_networkManager.OnClientConnectedCallback -= SpawnPlayer;
			}
		}

		private void SpawnPlayer(ulong clientId)
		{
			if (!_networkManager.IsServer ||
				_playerPrefab == null ||
				!_networkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
				client.PlayerObject != null)
			{
				return;
			}

			NetworkObject player = _resolver.Instantiate(
				_playerPrefab,
				FindSafeSpawnPosition(clientId),
				Quaternion.identity
			);

			try
			{
				player.gameObject.SetActive(true);
				player.SpawnAsPlayerObject(clientId, true);
			}
			catch (Exception exception)
			{
				UnityLogger.LogException(exception);
			}

			if (!player.IsSpawned)
			{
				UnityLogger.LogWarning($"Player object for client {clientId} failed to spawn and was destroyed.");
				Object.Destroy(player.gameObject);
			}
		}

		private Vector3 FindSafeSpawnPosition(ulong clientId)
		{
			Vector3 leastCrowded = GetSpawnCandidate(clientId, 0);
			int fewestBlockers = int.MaxValue;

			for (int attempt = 0; attempt < MaximumSpawnAttempts; attempt++)
			{
				Vector3 candidate = GetSpawnCandidate(clientId, attempt);
				int blockers = CountBlockers(candidate);

				if (blockers == 0)
				{
					return candidate;
				}

				if (blockers < fewestBlockers)
				{
					fewestBlockers = blockers;
					leastCrowded = candidate;
				}
			}

			UnityLogger.LogWarning(
				$"No free spawn position for client {clientId}; using the least crowded one ({fewestBlockers} blockers).");

			return leastCrowded;
		}

		private int CountBlockers(Vector2 candidate)
		{
			if (_spawnBlockingLayers.value == 0)
			{
				return 0;
			}

			ContactFilter2D filter = new()
			{
				useLayerMask = true,
				layerMask = _spawnBlockingLayers,
				useTriggers = true
			};

			return Physics2D.OverlapCircle(candidate, SpawnClearance, filter, _blockerBuffer);
		}

		private static Vector3 GetSpawnCandidate(ulong clientId, int attempt)
		{
			float angle = (clientId + (ulong)attempt) * GoldenAngle * Mathf.Deg2Rad;
			float radius = SpawnRadius + attempt / 6 * SpawnRadiusStep;

			return new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
		}
	}
}
