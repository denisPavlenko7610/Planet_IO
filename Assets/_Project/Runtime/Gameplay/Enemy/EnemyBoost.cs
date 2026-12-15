using UnityEngine;

namespace PlanetIO
{
	internal sealed class EnemyBoost
	{
		private readonly Enemy _enemy;
		private readonly Transform _owner;
		private Transform _dropPoint;
		private float _remaining;
		private float _cooldown;
		private float _tick;

		public EnemyBoost(Enemy enemy, Transform owner)
		{
			_enemy = enemy;
			_owner = owner;
		}

		public void Stop()
		{
			_remaining = 0f;
			_tick = 0f;
			_enemy?.SetBoosting(false);
		}

		public void Reset()
		{
			Stop();
			_cooldown = 0f;
		}

		public void Update(
			float deltaTime,
			BotDifficulty difficulty,
			BotDifficultyTuning tuning,
			bool evading,
			PlanetBody huntTarget,
			float alignment,
			IFoodService food,
			Vector2 direction)
		{
			_cooldown = Mathf.Max(0f, _cooldown - deltaTime);
			bool hunting = huntTarget != null;
			float distance = hunting ? Vector2.Distance(_owner.position, huntTarget.transform.position) : 0f;
			bool wanted = BotDifficultyRules.ShouldBoost(
				difficulty,
				evading,
				hunting,
				_enemy.Capacity,
				Mathf.Max(_enemy.InitialCapacity, _enemy.MinCapacity),
				hunting ? huntTarget.Capacity : 0f,
				distance,
				alignment
			);

			if (_remaining <= 0f && _cooldown <= 0f && wanted)
			{
				_remaining = tuning.BoostSeconds;
				_cooldown = _remaining + tuning.BoostCooldown;
				_tick = 0f;
			}

			if (!wanted || _remaining <= 0f)
			{
				Stop();

				return;
			}

			_remaining = Mathf.Max(0f, _remaining - deltaTime);
			_tick -= deltaTime;
			if (_tick <= 0f)
			{
				if (!_enemy.TrySpendBoostMass(out float spent))
				{
					Stop();

					return;
				}

				_tick += BotDifficultyRules.BoostTickSeconds;
				DropFood(food, direction, spent);
			}

			_enemy.SetBoosting(_remaining > 0f);
		}

		private void DropFood(IFoodService food, Vector2 direction, float spent)
		{
			if (food == null)
			{
				return;
			}

			if (_dropPoint == null)
			{
				_dropPoint = new GameObject(RuntimeNames.BoostDropPoint).transform;
				_dropPoint.SetParent(_owner, false);
			}

			_enemy.DropBoostFood(
				food,
				_dropPoint,
				direction,
				spent * BotDifficultyRules.BoostFoodFraction
			);
		}
	}
}
