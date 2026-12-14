using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace PlanetIO
{
	[CreateAssetMenu(menuName = "Planet IO/Assets/Actor Prefab Catalog")]
	public sealed class ActorPrefabCatalog : ScriptableObject
	{
		[SerializeField] private NetworkObject _player;
		[SerializeField] private List<Enemy> _enemies = new();
		[SerializeField] private List<Comet> _comets = new();

		public NetworkObject Player => _player;
		public IReadOnlyList<Enemy> Enemies => _enemies;
		public IReadOnlyList<Comet> Comets => _comets;

#if UNITY_EDITOR
		private void OnValidate()
		{
			if (_player == null)
			{
				Debug.LogWarning($"[ActorPrefabCatalog] '{name}' has no player prefab.", this);
			}

			if (_enemies.Count == 0 || _enemies.Exists(prefab => prefab == null))
			{
				Debug.LogWarning($"[ActorPrefabCatalog] '{name}' has no enemy prefabs or contains an empty slot.", this);
			}

			if (_comets.Count == 0 || _comets.Exists(prefab => prefab == null))
			{
				Debug.LogWarning($"[ActorPrefabCatalog] '{name}' has no comet prefabs or contains an empty slot.", this);
			}
		}
#endif
	}
}
