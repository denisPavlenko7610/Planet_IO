using UnityEngine;

namespace PlanetIO
{
	internal sealed class EnemyDash
	{
		private readonly float _chance;
		private readonly float _duration;
		private readonly float _minimumInterval;
		private readonly float _maximumInterval;
		private readonly float _smoothTurnSpeed;
		private readonly float _dashTurnSpeed;
		private bool _enabled;
		private float _remaining;
		private float _nextDelay;

		public EnemyDash(
			float chance,
			float duration,
			float minimumInterval,
			float maximumInterval,
			float smoothTurnSpeed,
			float dashTurnSpeed)
		{
			_chance = chance;
			_duration = duration;
			_minimumInterval = minimumInterval;
			_maximumInterval = maximumInterval;
			_smoothTurnSpeed = smoothTurnSpeed;
			_dashTurnSpeed = dashTurnSpeed;
		}

		public void Initialize()
		{
			_enabled = Random.value < _chance;
			_remaining = 0f;
			_nextDelay = NextDelay();
		}

		public void Trigger()
		{
			if (_enabled)
			{
				Start();
			}
		}

		public float UpdateTurnSpeed(float deltaTime)
		{
			if (_enabled)
			{
				if (_remaining > 0f)
				{
					_remaining = Mathf.Max(0f, _remaining - deltaTime);
				}
				else
				{
					_nextDelay -= deltaTime;
					if (_nextDelay <= 0f)
					{
						Start();
					}
				}
			}

			return EnemyDecisionRules.GetTurnSpeed(_smoothTurnSpeed, _dashTurnSpeed, _remaining);
		}

		private void Start()
		{
			_remaining = _duration;
			_nextDelay = NextDelay();
		}

		private float NextDelay()
		{
			return Random.Range(_minimumInterval, Mathf.Max(_minimumInterval, _maximumInterval));
		}
	}
}
