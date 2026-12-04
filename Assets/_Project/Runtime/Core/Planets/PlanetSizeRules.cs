using UnityEngine;

namespace PlanetIO
{
    public static class PlanetSizeRules
    {
        public const float ReferenceCapacity = 0.08f;
        public const float MaximumCapacity = 8f;
        public const float AreaExponent = 0.5f;
		public const float LateGrowthCapacity = 2f;
		private const float LateAreaExponent = 0.25f;
        private const float MinimumCapacity = 0.0001f;

		public const float GrowthSettleSeconds = 0.45f;

		public static float SmoothGrowth(float current, float target, float deltaTime)
		{
			if (target <= current) return target;
			float blend = 1f - Mathf.Exp(-3f * Mathf.Max(0f, deltaTime) / GrowthSettleSeconds);
			return Mathf.Lerp(current, target, blend);
		}

        public static float Scale(float capacity)
        {
			float earlyCapacity = Mathf.Clamp(capacity, MinimumCapacity, LateGrowthCapacity);
			float earlyScale = ReferenceCapacity * Mathf.Pow(earlyCapacity / ReferenceCapacity, AreaExponent);
			float lateRatio = Mathf.Max(1f, capacity / LateGrowthCapacity);

			return earlyScale * Mathf.Pow(lateRatio, LateAreaExponent);
        }
    }
}
