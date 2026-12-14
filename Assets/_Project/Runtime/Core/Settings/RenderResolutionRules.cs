using System;

namespace PlanetIO
{
	public static class RenderResolutionRules
	{
		public const int StandardMaxShortSide = 1080;
		public const int LowMaxShortSide = 720;
		public const float MinScale = 0.5f;
		public const float MaxScale = 1f;

		public static int MaxShortSide(DeviceTier tier)
		{
			return tier == DeviceTier.Low ? LowMaxShortSide : StandardMaxShortSide;
		}

		public static float Scale(int screenWidth, int screenHeight, float assetScale, int maxShortSide)
		{
			float baseScale = assetScale > 0f ? Math.Clamp(assetScale, MinScale, MaxScale) : MaxScale;
			int shortSide = Math.Min(screenWidth, screenHeight);
			if (shortSide <= 0 || maxShortSide <= 0)
			{
				return baseScale;
			}

			float cap = maxShortSide / (float)shortSide;

			return Math.Max(MinScale, Math.Min(baseScale, cap));
		}
	}
}
