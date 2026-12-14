using System;
using System.Collections.Generic;
using PlanetIO.Infrastructure.Audio;
using RD.SceneFlow;
using UnityEngine;

namespace PlanetIO.Bootstrap
{
	[CreateAssetMenu(menuName = "Planet IO/Assets/Game Asset Catalog")]
	public sealed class GameAssetCatalog : ScriptableObject
	{
		[SerializeField] private SceneCatalog _scenes;
		[SerializeField] private PlanetSkinCatalog _skins;
		[SerializeField] private SfxCatalog _sfx;
		[SerializeField] private ActorPrefabCatalog _actors;
		[SerializeField] private VfxPrefabCatalog _vfx;
		[SerializeField] private FoodVisualCatalog _food;

		public SceneCatalog Scenes => _scenes;
		public PlanetSkinCatalog Skins => _skins;
		public SfxCatalog Sfx => _sfx;
		public ActorPrefabCatalog Actors => _actors;
		public VfxPrefabCatalog Vfx => _vfx;
		public FoodVisualCatalog Food => _food;

		public void Validate()
		{
			List<string> missing = new();

			if (_scenes == null)
			{
				missing.Add(nameof(_scenes));
			}

			if (_skins == null)
			{
				missing.Add(nameof(_skins));
			}

			if (_sfx == null)
			{
				missing.Add(nameof(_sfx));
			}

			if (_actors == null)
			{
				missing.Add(nameof(_actors));
			}

			if (_vfx == null)
			{
				missing.Add(nameof(_vfx));
			}

			if (_food == null)
			{
				missing.Add(nameof(_food));
			}

			if (missing.Count > 0)
			{
				throw new InvalidOperationException(
					$"[GameAssetCatalog] '{name}' is missing catalogs: {string.Join(", ", missing)}.");
			}
		}

#if UNITY_EDITOR
		private void OnValidate()
		{
			if (_scenes == null || _skins == null || _sfx == null || _actors == null || _vfx == null || _food == null)
			{
				Debug.LogWarning($"[GameAssetCatalog] '{name}' has an empty catalog slot.", this);
			}
		}
#endif
	}
}
