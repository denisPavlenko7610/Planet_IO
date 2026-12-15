using UnityEngine;

namespace PlanetIO
{
	[DisallowMultipleComponent]
	public sealed class CometTailView : MonoBehaviour
	{
		private const float MinimumVertexDistance = 0.08f;
		private const int CapVertexCount = 3;
		private const float MinimumTrailWidth = 0.12f;
		private const float MaximumTrailWidth = 1.2f;
		private const float TailScaleFactor = 0.65f;
		private const float MaximumTeleportDistance = 1f;
		private const float TeleportSpeedFactor = 20f;
		private const float MinimumEmittedDistance = 0.00001f;

		private TrailRenderer _trail;
		[SerializeField] private Material _material;
		private Comet _comet;
		private Vector3 _previous;

		private void Awake()
		{
			_comet = GetComponent<Comet>();
			SpriteRenderer body = GetComponentInChildren<SpriteRenderer>();
			GameObject tail = new GameObject(RuntimeNames.CometTail);
			tail.transform.SetParent(transform, false);
			_trail = tail.AddComponent<TrailRenderer>();
			_trail.sharedMaterial = _material;
			MaterialPropertyBlock texture = new MaterialPropertyBlock();
			texture.SetTexture(RuntimeNames.MainTexture, OverlaySprites.Dot.texture);
			_trail.SetPropertyBlock(texture);
			_trail.time = CometRules.TailSeconds;
			_trail.minVertexDistance = MinimumVertexDistance;
			_trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
			Gradient gradient = new Gradient();
			gradient.SetKeys(
				new[]
				{
					new GradientColorKey(new Color(0.9f, 0.98f, 1f), 0f),
					new GradientColorKey(new Color(0.1f, 0.45f, 1f), 0.4f),
					new GradientColorKey(new Color(0.05f, 0.2f, 0.8f), 1f)
				},
				new[]
				{
					new GradientAlphaKey(1f, 0f),
					new GradientAlphaKey(0.85f, 0.45f),
					new GradientAlphaKey(0f, 1f)
				});
			_trail.colorGradient = gradient;
			_trail.numCapVertices = CapVertexCount;
			_trail.sortingLayerID = body != null ? body.sortingLayerID : 0;
			_trail.sortingOrder = body != null ? body.sortingOrder - 1 : -1;
			Clear();
		}

		private void OnEnable() => Clear();
		private void OnDisable() => Clear();

		public void Clear()
		{
			_previous = transform.position;
			if (_trail != null)
			{
				_trail.emitting = false;
				_trail.Clear();
			}
		}

		private void LateUpdate()
		{
			float distance = Vector3.Distance(transform.position, _previous);
			if (!_comet.IsSpawned || distance > Mathf.Max(MaximumTeleportDistance, Time.deltaTime * TeleportSpeedFactor))
			{
				Clear();

				return;
			}

			_trail.widthMultiplier = Mathf.Clamp(transform.lossyScale.x * TailScaleFactor, MinimumTrailWidth, MaximumTrailWidth);
			_trail.emitting = distance > MinimumEmittedDistance;
			_previous = transform.position;
		}

	}
}
