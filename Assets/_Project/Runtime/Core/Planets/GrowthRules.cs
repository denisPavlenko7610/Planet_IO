namespace PlanetIO
{
    public static class GrowthRules
    {
        public static float FoodGrowth(float capacity, float eaterMultiplier, float valueMultiplier, float nutrition)
        {
            return nutrition > 0f ? nutrition : capacity * eaterMultiplier * valueMultiplier * 3f;
        }

		public static float ApplyFalloff(float growth, float currentCapacity, float falloff, bool isDroppedMass, bool ownBoostDrop = false)
		{
			if (ownBoostDrop || falloff <= 0f || currentCapacity <= 0f)
			{
				return growth;
			}

			float lateMass = System.Math.Max(0f, currentCapacity - PlanetSizeRules.LateGrowthCapacity);
			float effectiveMass = isDroppedMass ? lateMass : currentCapacity + lateMass * 2f;

			return growth / (1f + effectiveMass * falloff);
		}
    }
}