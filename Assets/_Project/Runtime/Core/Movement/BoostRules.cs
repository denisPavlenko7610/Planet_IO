using UnityEngine;

namespace PlanetIO
{
	public static class BoostRules
	{
		public const float MassFractionPerTick = 0.002f;
		public const int MaximumDrainTicksPerUpdate = 4;
		private const float MinimumDrainInterval = 0.01f;

		public static float Cost(float capacity, float flatCost, float costMultiplier)
		{
			float proportional = Mathf.Max(0f, capacity) * MassFractionPerTick;

			return Mathf.Max(flatCost, proportional) * Mathf.Max(0f, costMultiplier);
		}

		public static int ConsumeDrainTicks(ref float timer, float deltaTime, float interval)
		{
			float step = Mathf.Max(MinimumDrainInterval, interval);
			timer -= Mathf.Max(0f, deltaTime);
			int ticks = 0;
			while (timer <= 0f && ticks < MaximumDrainTicksPerUpdate)
			{
				timer += step;
				ticks++;
			}

			if (timer <= 0f)
			{
				timer = step;
			}

			return ticks;
		}
	}
}
