using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PlanetIO
{
	public sealed class WorldFeatureView : IDisposable
	{
		private static readonly Color StarColor = new(1f, 0.85f, 0.35f, 0.9f);
		private static readonly Color WormholeColor = new(0.7f, 0.4f, 1f, 0.9f);
		private static readonly Color NebulaColor = new(0.4f, 0.55f, 1f, 0.14f);
		private static readonly Color BandColor = new(1f, 0.55f, 0.2f, 0.12f);

		private readonly Transform _root;
		private readonly SpriteRenderer _band;
		private readonly SpriteRenderer _supernova;
		private readonly SpriteRenderer _portalARing;
		private readonly SpriteRenderer _portalBRing;
		private readonly BlackHoleVisual _blackHole;
		private readonly Vector2 _portalA;
		private readonly Vector2 _portalB;

		public WorldFeatureView(Vector2[] stars, MapDisc[] nebulae, Vector2 portalA, Vector2 portalB)
		{
			_portalA = portalA;
			_portalB = portalB;
			_root = new GameObject(RuntimeNames.WorldFeatures).transform;
			SceneContainers.Attach(_root, SceneContainers.Effects);

			foreach (MapDisc disc in nebulae)
			{
				SpriteRenderer nebula = Create(RuntimeNames.Nebula, OverlaySprites.Dot, NebulaColor, 30);
				Place(nebula, disc.Center, disc.Radius * 2f);
			}

			foreach (Vector2 star in stars)
			{
				SpriteRenderer core = Create(RuntimeNames.Star, OverlaySprites.Dot, StarColor, -5);
				Place(core, star, MapFeatureRules.StarRadius * 2f);
				SpriteRenderer zone = Create(RuntimeNames.StarZone, OverlaySprites.Ring, new Color(1f, 0.85f, 0.35f, 0.18f), -40);
				Place(zone, star, MapFeatureRules.StarZoneRadius * 2f);
			}

			_portalARing = Create("WormholeA", OverlaySprites.Ring, WormholeColor, -6);
			_portalBRing = Create("WormholeB", OverlaySprites.Ring, WormholeColor, -6);
			Place(_portalARing, _portalA, MapFeatureRules.WormholeRadius * 2.4f);
			Place(_portalBRing, _portalB, MapFeatureRules.WormholeRadius * 2.4f);

			_band = Create("MeteorBand", OverlaySprites.Dot, BandColor, -20);
			_supernova = Create("Supernova", OverlaySprites.Dot, StarColor, -4);
			_blackHole = new BlackHoleVisual(_root);
			SetVisible(false, _band, _supernova);
		}

		public void Update(double now, WorldEventPhase phase, in CosmicEvent worldEvent)
		{
			float pulse = 0.5f + 0.5f * Mathf.Sin((float)now * 3f);
			float portalScale = MapFeatureRules.WormholeRadius * (2.4f + 0.3f * pulse);
			Place(_portalARing, _portalA, portalScale);
			Place(_portalBRing, _portalB, portalScale);

			bool active = phase != WorldEventPhase.Idle;
			SetVisible(active && worldEvent.Type == CosmicEventType.MeteorShower, _band);
			SetVisible(active && worldEvent.Type == CosmicEventType.Supernova, _supernova);
			bool blackHoleActive = phase == WorldEventPhase.Active && worldEvent.Type == CosmicEventType.BlackHole;
			_blackHole.SetVisible(blackHoleActive);

			if (!active)
			{
				return;
			}

			switch (worldEvent.Type)
			{
				case CosmicEventType.MeteorShower:
					Place(_band, worldEvent.Position, 1f);
					_band.transform.localScale = new Vector3(
						(float)(worldEvent.Speed * worldEvent.DurationSeconds), CosmicEventRules.MeteorBandHalfWidth * 2f, 1f);
					_band.transform.rotation = DirectionMath.DirectionToRotation(worldEvent.Direction);
					Color band = BandColor;
					band.a = phase == WorldEventPhase.Warning ? 0.08f + 0.06f * pulse : 0.14f;
					_band.color = band;
					break;

				case CosmicEventType.Supernova:
					double progress = Mathf.Clamp01((float)((now - worldEvent.StartTime) / worldEvent.DurationSeconds));
					float rate = Mathf.Lerp(2f, 9f, (float)progress);
					float beat = 0.5f + 0.5f * Mathf.Sin((float)now * rate);
					Place(_supernova, worldEvent.Position, Mathf.Lerp(3f, 7f, (float)progress) * (0.85f + 0.3f * beat));
					break;

				case CosmicEventType.BlackHole when blackHoleActive:
					_blackHole.Update(worldEvent.PositionAt(now), (float)(now - worldEvent.StartTime));
					break;
			}
		}

		public void Dispose()
		{
			_blackHole.Dispose();

			if (_root != null)
			{
				Object.Destroy(_root.gameObject);
			}
		}

		private SpriteRenderer Create(string objectName, Sprite sprite, Color color, int order)
		{
			GameObject created = new(objectName);
			created.transform.SetParent(_root, false);
			SpriteRenderer renderer = created.AddComponent<SpriteRenderer>();
			renderer.sprite = sprite;
			renderer.color = color;
			renderer.sortingOrder = order;

			return renderer;
		}

		private static void Place(SpriteRenderer renderer, Vector2 position, float diameter)
		{
			if (renderer == null)
			{
				return;
			}

			renderer.transform.position = new Vector3(position.x, position.y, 0f);
			renderer.transform.localScale = new Vector3(diameter, diameter, 1f);
		}

		private static void SetVisible(
			bool visible,
			SpriteRenderer first,
			SpriteRenderer second = null,
			SpriteRenderer third = null)
		{
			Apply(first, visible);
			Apply(second, visible);
			Apply(third, visible);
		}

		private static void Apply(SpriteRenderer renderer, bool visible)
		{
			if (renderer != null && renderer.enabled != visible)
			{
				renderer.enabled = visible;
			}
		}
	}
}
