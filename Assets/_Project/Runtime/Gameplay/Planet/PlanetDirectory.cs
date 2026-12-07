using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PlanetIO
{
	public sealed class PlanetDirectory : IPlayerRegistry
	{
		public const float LeaderMinimumCapacity = 0.4f;
		private const float LeaderRefreshSeconds = 0.5f;

		private readonly NetworkManager _networkManager;
		private readonly List<PlanetBody> _planets = new();
		private NetworkObject _localPlayerObject;
		private Player _localPlayer;
		private float _nextLeaderRefresh;
		private ulong _leaderId = ulong.MaxValue;

		public PlanetDirectory(NetworkManager networkManager)
		{
			_networkManager = networkManager;
		}

		public IReadOnlyList<PlanetBody> All => _planets;

		public int Count
		{
			get
			{
				int count = 0;
				foreach (PlanetBody planet in _planets)
				{
					if (planet is Player)
					{
						count++;
					}
				}

				return count;
			}
		}

		public Player LocalPlayer
		{
			get
			{
				NetworkObject playerObject = _networkManager.LocalClient?.PlayerObject;
				if (playerObject == null || !playerObject.IsSpawned)
				{
					_localPlayerObject = null;
					_localPlayer = null;

					return null;
				}

				if (playerObject != _localPlayerObject)
				{
					_localPlayerObject = playerObject;
					playerObject.TryGetComponent(out _localPlayer);
				}

				return _localPlayer;
			}
		}

		public void Register(PlanetBody planet)
		{
			if (planet != null && !_planets.Contains(planet))
			{
				_planets.Add(planet);
			}
		}

		public void Unregister(PlanetBody planet)
		{
			_planets.Remove(planet);
		}

		public bool IsAnyPlayerWithinDistance(Vector2 position, float maxDistance)
		{
			float maxDistanceSquared = maxDistance * maxDistance;
			foreach (PlanetBody planet in _planets)
			{
				if (planet is Player player && player != null && player.IsSpawned && !player.IsDefeated &&
					((Vector2)player.transform.position - position).sqrMagnitude <= maxDistanceSquared)
				{
					return true;
				}
			}

			return false;
		}

		public ulong ResolveLeaderId()
		{
			if (Time.time < _nextLeaderRefresh)
			{
				return _leaderId;
			}

			_nextLeaderRefresh = Time.time + LeaderRefreshSeconds;
			_leaderId = FindLeaderId();

			return _leaderId;
		}

		private ulong FindLeaderId()
		{
			PlanetBody leader = null;
			for (int index = 0; index < _planets.Count; index++)
			{
				PlanetBody planet = _planets[index];
				if (planet == null ||
					!planet.isActiveAndEnabled ||
					!planet.IsSpawned ||
					!planet.AreMoonsVisible ||
					planet.Capacity < LeaderMinimumCapacity)
				{
					continue;
				}

				if (leader == null ||
					planet.Capacity > leader.Capacity ||
					planet.Capacity == leader.Capacity && planet.NetworkObjectId < leader.NetworkObjectId)
				{
					leader = planet;
				}
			}

			return leader != null ? leader.NetworkObjectId : ulong.MaxValue;
		}
	}
}
