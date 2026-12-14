using System;

namespace PlanetIO
{
	public static class PerkProgress
	{
		private const int ChoiceBits = 4;
		private const int ChoiceMask = (1 << ChoiceBits) - 1;

		public static byte Pack(int highestTier, int pendingChoices)
		{
			int tierSteps = Math.Clamp(highestTier - TierRules.MinTier, 0, ChoiceMask);
			int choices = Math.Clamp(pendingChoices, 0, ChoiceMask);

			return (byte)(tierSteps << ChoiceBits | choices);
		}

		public static int NextPerkTier(byte packed) => TierRules.MinTier + (packed >> ChoiceBits) + 1;

		public static int PendingChoices(byte packed) => packed & ChoiceMask;
	}
}
