using System;
using Unity.Netcode;
using UnityEngine;
using VContainer;
using Random = UnityEngine.Random;

namespace PlanetIO
{
	[DisallowMultipleComponent]
	[RequireComponent(typeof(Rigidbody2D))]
	public sealed class CometMovement : NetworkBehaviour
	{
		private const int SpawnAttempts = 24;
		private const float SpawnPositionPadding = 4f;
		private const float TargetPositionPadding = 20f;
		private const float FallbackPosition = -100f;
		private const float MinimumTrailInterval = 0.5f;
		private const float RetrySeconds = 1f;

		[SerializeField] private Rigidbody2D _rigidbody2D;
		[SerializeField] private Transform _cometTransform;

		private IGameStateService _gameStateService;
		private Collider2D _collider;
		private Vector2 _direction = Vector2.right;
		private float _normalSpeed;
		private ICometFoodTrail _foodSpawner;
		private IPlayerRegistry _players;
		private float _foodTimer;
		private float _retryTimer;
		private bool _waiting;

		[Inject]
		public void ConstructFlight(ICometFoodTrail foodSpawner, IPlayerRegistry players)
		{
			_foodSpawner = foodSpawner;
			_players = players;
		}

		private void Awake()
		{
			_rigidbody2D ??= GetComponent<Rigidbody2D>();
			_cometTransform ??= transform;
			_collider = GetComponent<Collider2D>();
		}

		[Inject]
		public void Construct(IGameStateService gameStateService)
		{
			_gameStateService = gameStateService ?? throw new ArgumentNullException(nameof(gameStateService));
		}

		public override void OnNetworkSpawn()
		{
			base.OnNetworkSpawn();
			SceneContainers.Attach(transform, SceneContainers.Comets);
		}

		public override void OnNetworkDespawn()
		{
			StopMovement();
			base.OnNetworkDespawn();
		}

		private void FixedUpdate()
		{
			if (!IsSpawned || !IsServer || _rigidbody2D == null)
			{
				return;
			}

			if (_gameStateService?.IsGameplayActive != true)
			{
				StopMovement();

				return;
			}

			if (_waiting)
			{
				_retryTimer -= Time.fixedDeltaTime;
				if (_retryTimer <= 0f)
				{
					Randomize();
				}

				return;
			}

			Move();
			_foodTimer -= Time.fixedDeltaTime;
			if (_foodTimer <= 0f)
			{
				_foodTimer = CometRules.TrailInterval;
				float radius = _collider.bounds.extents.magnitude;
				_foodSpawner?.TryLeaveCometFood(CometRules.FoodPosition(transform.position, _direction, radius));
			}
		}

		public void Randomize()
		{
			if (!IsServer)
			{
				return;
			}

			for (int attempt = 0; attempt < SpawnAttempts; attempt++)
			{
				Vector2 position = WorldBounds.RandomPosition(SpawnPositionPadding);
				if (_players?.IsAnyPlayerWithinDistance(position, CometRules.SpawnClearance) == true)
				{
					continue;
				}

				Vector2 target = WorldBounds.RandomPosition(TargetPositionPadding);
				Launch(position, target - position, Random.Range(CometRules.MinimumSpeed, CometRules.MaximumSpeed));

				return;
			}

			Launch(
				new Vector2(WorldBounds.Area.xMin + FallbackPosition, WorldBounds.Area.yMin + FallbackPosition),
				Vector2.right,
				0f
			);
			_waiting = true;
			_retryTimer = RetrySeconds;
			StopMovement();
		}

		public void Launch(Vector2 position, Vector2 direction, float speed)
		{
			if (!IsServer)
			{
				return;
			}

			_direction = DirectionMath.NormalizedOrRight(direction);
			_normalSpeed = Mathf.Max(0f, speed);
			_waiting = false;
			_foodTimer = Random.Range(MinimumTrailInterval, CometRules.TrailInterval);
			_cometTransform.rotation = DirectionMath.DirectionToRotation(_direction);
			transform.position = position;

			if (IsSpawned && TryGetComponent(out Unity.Netcode.Components.NetworkTransform networkTransform))
			{
				networkTransform.Teleport(position, _cometTransform.rotation, transform.localScale);
			}

			if (IsSpawned)
			{
				ClearTailRpc();
			}

			StopMovement();
		}

		[Rpc(SendTo.Everyone)]
		private void ClearTailRpc() => GetComponent<CometTailView>()?.Clear();

		public void Move()
		{
			_rigidbody2D.linearVelocity = _direction * _normalSpeed;
		}

		private void StopMovement()
		{
			if (_rigidbody2D != null)
			{
				_rigidbody2D.linearVelocity = Vector2.zero;
			}
		}
	}
}