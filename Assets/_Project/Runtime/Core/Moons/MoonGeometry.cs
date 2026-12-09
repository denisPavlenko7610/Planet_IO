using UnityEngine;

namespace PlanetIO
{
	public static class MoonGeometry
	{
		public static bool TryFindNearest(
			in MoonRing ring, Vector2 point, float maxDistance, double time, out Vector2 position)
		{
			position = default;
			float bestDistanceSquared = maxDistance * maxDistance;
			bool found = false;

			for (int index = 0; index < ring.Slots; index++)
			{
				if (!ring.IsAlive(index))
				{
					continue;
				}

				Vector2 candidate = ring.PositionOf(index, time);
				float distanceSquared = (candidate - point).sqrMagnitude;
				if (distanceSquared <= bestDistanceSquared)
				{
					bestDistanceSquared = distanceSquared;
					position = candidate;
					found = true;
				}
			}

			return found;
		}

		public static bool TryFindClash(
			in MoonRing first, in MoonRing second, double time, out int firstMoon, out int secondMoon, out Vector2 point)
		{
			point = default;
			firstMoon = secondMoon = -1;

			float reach = first.Extent + second.Extent;
			if ((first.Center - second.Center).sqrMagnitude > reach * reach)
			{
				return false;
			}

			float limit = first.MoonRadius + second.MoonRadius;
			float limitSquared = limit * limit;

			for (int a = 0; a < first.Slots; a++)
			{
				if (!first.IsAlive(a))
				{
					continue;
				}

				Vector2 positionA = first.PositionOf(a, time);

				for (int b = 0; b < second.Slots; b++)
				{
					if (!second.IsAlive(b))
					{
						continue;
					}

					Vector2 positionB = second.PositionOf(b, time);
					if ((positionA - positionB).sqrMagnitude <= limitSquared)
					{
						firstMoon = a;
						secondMoon = b;
						point = (positionA + positionB) * 0.5f;

						return true;
					}
				}
			}

			return false;
		}
	}
}
