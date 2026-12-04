using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PlanetIO.Application
{
	public sealed partial class WorldDirector
	{
		private sealed class BlackHoleVisual : IDisposable
		{
			private const int DustCount = 28;
			private const int TextureSize = 256;
			private const float Radius = CosmicEventRules.BlackHoleRadius;
			private static readonly Color Amber = new(1f, 0.61f, 0.25f, 0.94f);
			private static readonly Color Violet = new(0.64f, 0.29f, 1f, 0.75f);
			private static readonly Color DustColor = new(0.82f, 0.66f, 1f);

			private readonly Transform _container;
			private readonly Sprite _disc;
			private readonly Sprite _spiral;
			private readonly SpriteRenderer _outerStream;
			private readonly SpriteRenderer _innerStream;
			private readonly SpriteRenderer[] _dust = new SpriteRenderer[DustCount];

			public BlackHoleVisual(Transform parent)
			{
				_container = new GameObject("Black Hole").transform;
				_container.SetParent(parent, false);
				_disc = BuildSprite(false);
				_spiral = BuildSprite(true);

				Create("Gravity boundary", OverlaySprites.Ring, new Color(0.65f, 0.36f, 1f, 0.14f),
					CosmicEventRules.BlackHoleZoneRadius * 2f, -17);
				_outerStream = Create("Outer accretion stream", _spiral, Violet, Radius * 6.4f, -16);
				_innerStream = Create("Inner accretion stream", _spiral, Amber, Radius * 4.35f, -15);
				Create("Dark core", _disc, new Color(0.009f, 0.004f, 0.023f), Radius * 2f, -12);
				Create("Event horizon", OverlaySprites.Ring, new Color(1f, 0.76f, 0.48f, 0.96f),
					Radius * 2.035f, -11);

				for (int index = 0; index < DustCount; index++)
				{
					_dust[index] = Create("Infalling dust", OverlaySprites.Dot, DustColor, 1f, -13);
				}

				SetVisible(false);
			}

			public void SetVisible(bool visible)
			{
				if (_container.gameObject.activeSelf != visible)
				{
					_container.gameObject.SetActive(visible);
				}
			}

			public void Update(Vector2 position, float elapsed)
			{
				_container.position = position;
				_outerStream.transform.localRotation = Quaternion.Euler(0f, 0f, -elapsed * 17f);
				_innerStream.transform.localRotation = Quaternion.Euler(0f, 0f, 53f - elapsed * 36f);

				for (int index = 0; index < DustCount; index++)
				{
					float speed = 0.30f + (index % 5) * 0.035f;
					float phase = Mathf.Repeat(elapsed * speed + index * 0.618034f, 1f);
					float angle = index * 2.399963f - phase * 2.1f - elapsed * 0.29f;
					float outerRadius = Radius * (2.4f + (index % 7) * 0.20f);
					float radius = Mathf.Lerp(outerRadius, Radius * 1.05f, phase);
					Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
					float opacity = Mathf.SmoothStep(0f, 0.66f, Mathf.Sin(phase * Mathf.PI));
					float length = Mathf.Lerp(0.48f, 0.12f, phase);
					SpriteRenderer mote = _dust[index];
					mote.transform.SetLocalPositionAndRotation(offset, Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg + 32f));
					mote.transform.localScale = new Vector3(length, length * 0.38f, 1f);
					mote.color = new Color(DustColor.r, DustColor.g, DustColor.b, opacity);
				}
			}

			public void Dispose()
			{
				Object.Destroy(_disc.texture);
				Object.Destroy(_disc);
				Object.Destroy(_spiral.texture);
				Object.Destroy(_spiral);
			}

			private SpriteRenderer Create(string name, Sprite sprite, Color color, float diameter, int order)
			{
				GameObject child = new(name);
				child.transform.SetParent(_container, false);
				child.transform.localScale = new Vector3(diameter, diameter, 1f);
				SpriteRenderer renderer = child.AddComponent<SpriteRenderer>();
				renderer.sprite = sprite;
				renderer.color = color;
				renderer.sortingOrder = order;

				return renderer;
			}

			private static Sprite BuildSprite(bool spiral)
			{
				Texture2D texture = new(TextureSize, TextureSize, TextureFormat.RGBA32, true)
				{
					name = spiral ? "Black Hole Accretion" : "Black Hole Core",
					wrapMode = TextureWrapMode.Clamp,
					filterMode = FilterMode.Trilinear
				};
				Color32[] pixels = new Color32[TextureSize * TextureSize];
				for (int y = 0; y < TextureSize; y++)
				{
					for (int x = 0; x < TextureSize; x++)
					{
						Vector2 point = new Vector2(x + 0.5f, y + 0.5f) * (2f / TextureSize) - Vector2.one;
						float radius = point.magnitude;
						float opacity = spiral
							? StreamOpacity(radius, Mathf.Atan2(point.y, point.x))
							: Mathf.Clamp01((0.998f - radius) * TextureSize * 0.5f);
						pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(opacity * 255f));
					}
				}

				texture.SetPixels32(pixels);
				texture.Apply(true, true);

				return Sprite.Create(texture, new Rect(0f, 0f, TextureSize, TextureSize), new Vector2(0.5f, 0.5f),
					TextureSize, 0, SpriteMeshType.FullRect);
			}

			private static float StreamOpacity(float radius, float angle)
			{
				float inner = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.49f, radius));
				float outer = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.57f, 0.98f, radius));
				float twist = angle * 3f + radius * 12f;
				float arm = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(twist), 7f);
				float filament = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(twist * 3f + radius * 43f), 3f);
				float arc = 0.4f + 0.6f * (0.5f + 0.5f * Mathf.Cos(angle - radius * 7f));

				return inner * outer * (0.07f + arm * arc * (0.38f + 0.55f * filament));
			}
		}
	}
}
