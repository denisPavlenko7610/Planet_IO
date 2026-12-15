using System;
using RD.Attributes;
using Unity.Netcode;
using UnityEngine;
using VContainer;

namespace PlanetIO
{
	[RequireComponent(typeof(Rigidbody2D))]
	public sealed class PlayerMovement : NetworkBehaviour
	{
		[SerializeField, Assign] private Player _player;
		[SerializeField, Assign] private Rigidbody2D _rigidbody2D;

		public Player Player => _player;
		public Vector2 Direction { get; private set; } = Vector2.right;

		private Vector2 _desiredDirection = Vector2.right;
		private IBoostInput _boostInput;
		private IGameStateService _gameStateService;
		private float _currentSpeed;
		private float _turnVelocity;
		private bool _boostInputSubscribed;
		private bool _isBoosting;

		private void Awake()
		{
			_player ??= GetComponent<Player>();
			_rigidbody2D ??= GetComponent<Rigidbody2D>();
		}

		[Inject]
		public void Construct(IBoostInput boostInput, IGameStateService gameStateService)
		{
			UnsubscribeBoostInput();
			_boostInput = boostInput ?? throw new ArgumentNullException(nameof(boostInput));
			_gameStateService = gameStateService ?? throw new ArgumentNullException(nameof(gameStateService));
			_gameStateService.StateChanged -= OnGameStateChanged;
			_gameStateService.StateChanged += OnGameStateChanged;

			if (isActiveAndEnabled)
			{
				SubscribeBoostInput();
			}
		}

		private void OnGameStateChanged(GameState _, GameState newState)
		{
			if (newState != GameState.Playing)
			{
				ReleaseBoost();
			}
		}

		public override void OnDestroy()
		{
			if (_gameStateService != null)
			{
				_gameStateService.StateChanged -= OnGameStateChanged;
			}

			base.OnDestroy();
		}

		private void OnEnable()
		{
			SubscribeBoostInput();
		}

		public override void OnNetworkSpawn()
		{
			base.OnNetworkSpawn();
			_player.Defeated += ResetBoostInput;
			_player.Revived += ResetBoostInput;
		}

		public override void OnNetworkDespawn()
		{
			_player.Defeated -= ResetBoostInput;
			_player.Revived -= ResetBoostInput;
			_isBoosting = false;
			base.OnNetworkDespawn();
		}

		private void ResetBoostInput() => ReleaseBoost();

		private void OnDisable()
		{
			ReleaseBoost();
			UnsubscribeBoostInput();
		}

		private void ReleaseBoost()
		{
			bool wasBoosting = _isBoosting;
			_isBoosting = false;
			if (!wasBoosting || !IsOwner || !IsSpawned || _player == null)
			{
				return;
			}

			NetworkManager manager = NetworkManager;
			if (manager == null || !manager.IsListening || manager.ShutdownInProgress)
			{
				return;
			}

			_player.SetBoostRpc(false);
		}

		private void FixedUpdate()
		{
			if (!IsOwner || _player == null || _rigidbody2D == null)
			{
				return;
			}

			if (_player.IsDefeated ||
				_gameStateService?.IsGameplayActive != true)
			{
				_rigidbody2D.linearVelocity = Vector2.zero;
				_turnVelocity = 0f;

				return;
			}

			bool boosting = _isBoosting && _player.IsBoosting && _player.CanBoost;
			UpdateDirection(boosting);
			_currentSpeed = EffectiveSpeed(boosting);
			Move();
		}

		public float EffectiveSpeed(bool boosting)
		{
			float targetSpeed = boosting
				? MovementRules.PlayerBoostSpeed * PerkRules.BoostSpeedMultiplier(_player.PerkMask)
				: MovementRules.PlayerSpeed;

			return targetSpeed * _player.SpeedMultiplier;
		}

		public void Move()
		{
			float targetAngle = Mathf.Atan2(Direction.y, Direction.x) * Mathf.Rad2Deg;
			_rigidbody2D.MoveRotation(
				Mathf.MoveTowardsAngle(_rigidbody2D.rotation, targetAngle, MovementRules.TurnSpeed * Time.fixedDeltaTime)
			);
			_rigidbody2D.linearVelocity = WorldBounds.KeepInside(_rigidbody2D.position, Direction * _currentSpeed);
		}

		public void SetDirection(Vector2 moveInput)
		{
			if (moveInput.sqrMagnitude > DirectionMath.MinimumDirectionSquaredMagnitude)
			{
				_desiredDirection = moveInput.normalized;
			}
		}

		private void UpdateDirection(bool boosting)
		{
			float current = Mathf.Atan2(Direction.y, Direction.x) * Mathf.Rad2Deg;
			float target = Mathf.Atan2(_desiredDirection.y, _desiredDirection.x) * Mathf.Rad2Deg;
			float next = MovementRules.Turn(
				current,
				target,
				ref _turnVelocity,
				MovementRules.TurnSmoothTime * (boosting ? PerkRules.BoostTurnTimeMultiplier(_player.PerkMask) : 1f),
				MovementRules.TurnSpeed,
				Time.fixedDeltaTime
			);
			float radians = next * Mathf.Deg2Rad;
			Direction = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
		}

		private void SubscribeBoostInput()
		{
			if (_boostInput == null || _boostInputSubscribed)
			{
				return;
			}

			_boostInput.BoostChanged += OnBoostChanged;
			_boostInputSubscribed = true;
		}

		private void UnsubscribeBoostInput()
		{
			if (_boostInput == null || !_boostInputSubscribed)
			{
				return;
			}

			_boostInput.BoostChanged -= OnBoostChanged;
			_boostInputSubscribed = false;
		}

		private void OnBoostChanged(bool isBoosting)
		{
			if (!IsOwner || _player == null || _gameStateService?.IsGameplayActive != true)
			{
				return;
			}

			_isBoosting = isBoosting;
			_player.SetBoostRpc(isBoosting);
		}
	}
}
