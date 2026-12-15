using System;

namespace PlanetIO
{
	public static class FrameRateRules
	{
		public const int Unlimited = 0;
		public const int DefaultLimit = 60;

#if UNITY_WEBGL
		public const bool VSyncDefault = true;
#else
		public const bool VSyncDefault = false;
#endif

		private static readonly int[] Options = { 30, 60, 120, 144, 240, Unlimited };

		public static int Normalize(int limit)
		{
			return Array.IndexOf(Options, limit) >= 0 ? limit : DefaultLimit;
		}

		public static int Step(int limit, int step)
		{
			int index = Array.IndexOf(Options, Normalize(limit));
			int next = ((index + step) % Options.Length + Options.Length) % Options.Length;

			return Options[next];
		}

		public static int TargetFrameRate(int limit)
		{
			int normalized = Normalize(limit);

			return normalized == Unlimited ? -1 : normalized;
		}

		public static int VSyncCount(bool vsync)
		{
			return vsync ? 1 : 0;
		}
	}
}
