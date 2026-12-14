using UnityEngine;

namespace PlanetIO
{
	public sealed partial class Player
	{
		private void SetBorderTrigger(BorderTrigger borderTrigger)
		{
			if (_borderTrigger == borderTrigger)
			{
				return;
			}

			UnsubscribeFromBorderEvent();
			_borderTrigger = borderTrigger;
			SubscribeToBorderEvent();
		}

		private void SubscribeToBorderEvent()
		{
			if (_borderTrigger == null || _borderEventSubscribed)
			{
				return;
			}

			_borderTrigger.PlayerTriggered += OnBorderHit;
			_borderEventSubscribed = true;
		}

		private void UnsubscribeFromBorderEvent()
		{
			if (_borderTrigger == null || !_borderEventSubscribed)
			{
				return;
			}

			_borderTrigger.PlayerTriggered -= OnBorderHit;
			_borderEventSubscribed = false;
		}

		private void OnBorderHit(Player triggeringPlayer)
		{
			if (IsServer &&
				!IsDefeated &&
				triggeringPlayer == this &&
				!IsSpawnProtected)
			{
				TakeDamage(Mathf.Max(_boostMassCost, Capacity * _borderMassLoss) * IncomingDamageMultiplier, DamageSource.Border);
			}
		}
	}
}
