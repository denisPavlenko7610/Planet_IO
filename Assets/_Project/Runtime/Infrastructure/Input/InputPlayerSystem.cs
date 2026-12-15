using RD.Attributes;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PlanetIO
{
	public sealed class InputPlayerSystem : NetworkBehaviour
	{
		[SerializeField, Assign] private PlayerMovement _playerMovement;

		private PlayerControls _controls;

		#if (UNITY_WEBGL || UNITY_STANDALONE_WIN) && !UNITY_EDITOR
		private const float PointerDeadZoneFraction = 0.035f;
		private Camera _arenaCamera;
		private bool _desktopWeb;
		private bool _steeringWithMouse;
		#endif

		public override void OnNetworkSpawn()
		{
			base.OnNetworkSpawn();

			if (!IsOwner)
			{
				enabled = false;

				return;
			}

			EnableInput();
		}

		public override void OnNetworkDespawn()
		{
			ReleaseInput();
			base.OnNetworkDespawn();
		}

		private void OnEnable()
		{
			if (IsSpawned && IsOwner)
			{
				EnableInput();
			}
		}

		private void OnDisable()
		{
			ReleaseInput();
		}

		private void EnableInput()
		{
			if (_controls != null || !isActiveAndEnabled)
			{
				return;
			}

			_controls = new PlayerControls();
			_controls.Enable();
			_controls.Move.Movement.performed += UpdateInput;
			_controls.Move.Movement.canceled += CanceledInput;

			#if (UNITY_WEBGL || UNITY_STANDALONE_WIN) && !UNITY_EDITOR
			_desktopWeb = !Application.isMobilePlatform;
			_steeringWithMouse = false;
			#endif
		}

		private void UpdateInput(InputAction.CallbackContext context)
		{
			if (!IsOwner)
			{
				return;
			}

			Vector2 direction = _controls.Move.Movement.ReadValue<Vector2>();
			#if (UNITY_WEBGL || UNITY_STANDALONE_WIN) && !UNITY_EDITOR
			_steeringWithMouse = false;
			#endif
			_playerMovement.SetDirection(direction);
		}

		#if (UNITY_WEBGL || UNITY_STANDALONE_WIN) && !UNITY_EDITOR
		private void Update()
		{
			Mouse mouse = Mouse.current;
			if (!_desktopWeb || _controls == null || mouse == null || !Application.isFocused)
			{
				return;
			}

			Vector2 pointer = mouse.position.ReadValue();
			if (pointer.x < 0f || pointer.y < 0f || pointer.x >= Screen.width || pointer.y >= Screen.height)
			{
				return;
			}

			Vector2 manualDirection = _controls.Move.Movement.ReadValue<Vector2>();
			if (manualDirection.sqrMagnitude > DirectionMath.MinimumDirectionSquaredMagnitude)
			{
				return;
			}

			_steeringWithMouse |= mouse.delta.ReadValue().sqrMagnitude > 0f;
			if (!_steeringWithMouse)
			{
				return;
			}

			if (_arenaCamera == null)
			{
				_arenaCamera = Camera.main;
			}

			if (_arenaCamera == null)
			{
				return;
			}

			Vector2 planet = _arenaCamera.WorldToScreenPoint(_playerMovement.transform.position);
			Vector2 offset = pointer - planet;
			float deadZone = Screen.height * PointerDeadZoneFraction;
			_playerMovement.SetDirection(offset.sqrMagnitude > deadZone * deadZone ? offset : _playerMovement.Direction);
		}
		#endif

		private void CanceledInput(InputAction.CallbackContext context)
		{
			_playerMovement.SetDirection(Vector2.zero);
		}

		private void ReleaseInput()
		{
			if (_controls == null)
			{
				return;
			}

			_controls.Move.Movement.performed -= UpdateInput;
			_controls.Move.Movement.canceled -= CanceledInput;
			_controls.Disable();
			_controls.Dispose();
			_controls = null;
		}
	}
}