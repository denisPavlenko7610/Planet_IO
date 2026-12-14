using UnityEngine;

namespace PlanetIO
{
	public static class ScoreRules
	{
		public const float ScaleMultiplier = 100f;

		public static int CapacityToScore(float capacity) => Mathf.RoundToInt(capacity * ScaleMultiplier);
	}
}
