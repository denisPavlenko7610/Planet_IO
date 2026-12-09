using UnityEngine;

namespace PlanetIO
{
	public readonly struct MoonRing
	{
		public MoonRing(
			Vector2 center,
			float bodyRadius,
			int slots,
			byte aliveMask,
			float phaseDegrees,
			float orbitMultiplier,
			float orbitSpeedMultiplier)
		{
			Center = center;
			BodyRadius = bodyRadius;
			Slots = slots;
			AliveMask = aliveMask;
			PhaseDegrees = phaseDegrees;
			OrbitMultiplier = orbitMultiplier;
			OrbitSpeedMultiplier = orbitSpeedMultiplier;
		}

		public Vector2 Center { get; }

		public float BodyRadius { get; }

		public int Slots { get; }

		public byte AliveMask { get; }

		public float PhaseDegrees { get; }

		public float OrbitMultiplier { get; }

		public float OrbitSpeedMultiplier { get; }

		public float Extent => MoonRules.OuterExtent(BodyRadius, OrbitMultiplier);

		public float MoonRadius => MoonRules.MoonRadius(BodyRadius);

		public bool IsAlive(int index)
		{
			return index >= 0 && index < Slots && (AliveMask & (1 << index)) != 0;
		}

		public Vector2 PositionOf(int index, double time)
		{
			return MoonRules.Position(
				Center,
				BodyRadius,
				index,
				Slots,
				time,
				PhaseDegrees,
				OrbitMultiplier,
				OrbitSpeedMultiplier);
		}
	}
}
