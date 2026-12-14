using UnityEngine;

namespace PlanetIO
{
	[CreateAssetMenu(menuName = "Planet IO/Assets/Food Visual Catalog")]
	public sealed class FoodVisualCatalog : ScriptableObject
	{
		[SerializeField] private Sprite _sprite;
		[SerializeField] private Material _material;

		public Sprite Sprite => _sprite;
		public Material Material => _material;

#if UNITY_EDITOR
		private void OnValidate()
		{
			if (_sprite == null || _material == null)
			{
				Debug.LogWarning($"[FoodVisualCatalog] '{name}' is missing the sprite or the material.", this);
			}
		}
#endif
	}
}
