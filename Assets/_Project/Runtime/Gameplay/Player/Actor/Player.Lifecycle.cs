using Unity.Netcode;
using UnityEngine;

namespace PlanetIO
{
    public sealed partial class Player
    {
		protected override void DeathCheck(float capacity, float previousCapacity)
        {
            if (IsServer && capacity <= MinCapacity)
            {
				if (TryConsumeAblativeCrust(previousCapacity, true))
                {
                    return;
                }

				DefeatWithMass(previousCapacity, LastAttackerName, LastAttackerClientId, LastAttackerTier);
            }
        }

		public void Defeat(string killerName = null, ulong killerClientId = Constants.UnassignedClientId, int killerTier = 0)
		{
			DefeatWithMass(Capacity, killerName, killerClientId, killerTier);
		}

		internal void DefeatWithMass(float restoreCapacity, string killerName, ulong killerClientId, int killerTier, float? lootSource = null)
		{
            if (!IsServer || IsDefeated)
            {
                return;
            }

            if (!string.IsNullOrEmpty(killerName))
            {
				AnnounceDefeatRpc(killerName, killerClientId, killerTier);
            }

			ClearCapture();
            ResetBoost();
			_capacityAtDefeat = restoreCapacity;
            _lootDrop = _lootSpawnService?.SpawnLoot(transform.position, lootSource ?? Capacity);

            if (_rigidbody2D != null)
            {
                _rigidbody2D.linearVelocity = Vector2.zero;
            }

            ResetMoons();
            _networkDefeated.Value = true;
        }

        private void OnDefeatedChanged(bool _, bool isDefeated)
        {
            SetBodyActive(!isDefeated);

            if (isDefeated)
            {
                if (_rigidbody2D != null)
                {
                    _rigidbody2D.linearVelocity = Vector2.zero;
                }

                GameVfx.Death(transform.position, Color.white, Capacity);

                if (IsOwner)
                {
                    Defeated?.Invoke();
                }

                return;
            }

            if (IsOwner)
            {
                Revived?.Invoke();
            }
        }

        private void SetBodyActive(bool active)
        {
            if (TryGetComponent(out Collider2D bodyCollider))
            {
                bodyCollider.enabled = active;
            }

            if (TryGetComponent(out SpriteRenderer bodyRenderer))
            {
                bodyRenderer.enabled = active;
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void ContinueRpc()
        {
            if (!IsServer ||
                !IsDefeated ||
                _continueUsedThisLife)
            {
                return;
            }

            _continueUsedThisLife = true;
            _lootDrop?.Discard();
            _lootDrop = null;
            ResetBoost();
            Revive(_continueProtectionTime, Mathf.Max(InitialCapacity, _capacityAtDefeat * _continueMassFraction));
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RespawnRpc()
        {
            if (!IsServer ||
                !IsDefeated)
            {
                return;
            }

            _continueUsedThisLife = false;
            _lootDrop = null;
            ResetBoost();
			ResetPerksForNewLife();
			Capacity = InitialCapacity;
			ResetMoonMilestone();
			Teleport(PickRespawnPosition());
			Revive(_spawnInvincibilityTime, InitialCapacity);
        }

        private void Revive(float protectionTime, float capacity)
        {
            _invincibilityTimeRemaining = protectionTime;
			Capacity = capacity;
			_networkSpawnProtected.Value = protectionTime > 0f;
            _networkDefeated.Value = false;
            RefreshMoonSlots();
        }
    }
}