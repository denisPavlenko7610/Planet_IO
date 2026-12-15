using Unity.Netcode;
using UnityEngine;

namespace PlanetIO
{
	public sealed partial class Player
	{
		[Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
		public void SetBoostRpc(bool boosting)
		{
			SetServerBoosting(CanActInGameplay && boosting && CanBoost);
		}

		private void SetServerBoosting(bool boosting)
		{
			bool wasBoosting = _serverBoosting;
			_serverBoosting = boosting;
			_networkBoosting.Value = boosting;

			if (wasBoosting && !boosting)
			{
				OnBoostEnded();
			}
		}

		private void ResetBoost()
		{
			SetServerBoosting(false);
			_boostTimer = 0f;
		}

		private void UpdateBoost(float deltaTime)
		{
			if (!_serverBoosting || !CanActInGameplay || !CanBoost)
			{
				_boostTimer = 0f;
				if (_serverBoosting)
				{
					SetServerBoosting(false);
				}

				return;
			}

			int ticks = BoostRules.ConsumeDrainTicks(ref _boostTimer, deltaTime, _boostMassConsumptionInterval);
			float spent = 0f;
			for (int tick = 0; tick < ticks; tick++)
			{
				float cost = BoostCost;
				if (!Shrink(cost))
				{
					SetServerBoosting(false);

					break;
				}

				spent += cost;
				if (!CanBoost)
				{
					SetServerBoosting(false);

					break;
				}
			}

			if (spent > 0f)
			{
				CreateFoodBehindPlayer(spent);
			}
		}

		private void CreateFoodBehindPlayer(float cost)
		{
			Vector2 travelDirection = transform.right;
			if (_rigidbody2D != null && _rigidbody2D.linearVelocity.sqrMagnitude > 0.001f)
			{
				travelDirection = _rigidbody2D.linearVelocity;
			}

			DropBoostFood(FoodRespawnService, travelDirection, cost * BoostDropNutritionFraction);
		}

		private void OnBoostingChanged(bool _, bool boosting)
		{
			_visualEffects?.SetBoosting(boosting);
		}
	}
}
