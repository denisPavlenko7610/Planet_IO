using UnityEngine;

namespace PlanetIO
{
	[CreateAssetMenu(menuName = "Planet IO/Assets/Vfx Prefab Catalog")]
	public sealed class VfxPrefabCatalog : ScriptableObject
	{
		[SerializeField] private ParticleSystem _eat;
		[SerializeField] private ParticleSystem _death;
		[SerializeField] private ParticleSystem _impact;

		public ParticleSystem Eat => _eat;
		public ParticleSystem Death => _death;
		public ParticleSystem Impact => _impact;

#if UNITY_EDITOR
		private void OnValidate()
		{
			if (_eat == null || _death == null || _impact == null)
			{
				Debug.LogWarning($"[VfxPrefabCatalog] '{name}' has an empty effect slot.", this);
			}
		}
#endif
	}
}
