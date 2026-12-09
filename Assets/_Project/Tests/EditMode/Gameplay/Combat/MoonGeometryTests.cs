using NUnit.Framework;
using UnityEngine;

namespace PlanetIO.Tests
{
	public sealed class MoonGeometryTests
	{
		private static MoonRing Ring(Vector2 center, byte aliveMask, int slots = 4)
		{
			return new MoonRing(center, 1f, slots, aliveMask, 0f, 1f, 1f);
		}

		[Test]
		public void MoonRing_IsAlive_RespectsSlotCountAndMask()
		{
			MoonRing ring = Ring(Vector2.zero, 0b0101);

			Assert.That(ring.IsAlive(0), Is.True);
			Assert.That(ring.IsAlive(1), Is.False);
			Assert.That(ring.IsAlive(2), Is.True);
			Assert.That(ring.IsAlive(-1), Is.False);
			Assert.That(ring.IsAlive(4), Is.False);
		}

		[Test]
		public void TryFindNearest_ReturnsTheClosestAliveMoonWithinRange()
		{
			MoonRing ring = Ring(Vector2.zero, 0b0101);
			Vector2 expected = ring.PositionOf(0, 0d);

			bool found = MoonGeometry.TryFindNearest(ring, expected + new Vector2(0f, 0.1f), 0.5f, 0d, out Vector2 position);

			Assert.That(found, Is.True);
			Assert.That(position.x, Is.EqualTo(expected.x).Within(1e-4f));
			Assert.That(position.y, Is.EqualTo(expected.y).Within(1e-4f));
		}

		[Test]
		public void TryFindNearest_IgnoresBrokenMoons()
		{
			MoonRing ring = Ring(Vector2.zero, 0b0101);
			Vector2 brokenSlot = ring.PositionOf(1, 0d);

			bool found = MoonGeometry.TryFindNearest(ring, brokenSlot, 0.5f, 0d, out _);

			Assert.That(found, Is.False);
		}

		[Test]
		public void TryFindClash_ReportsTheFirstOverlappingPairAndItsMidpoint()
		{
			MoonRing first = Ring(Vector2.zero, 0b1111);
			MoonRing second = Ring(new Vector2(3.4f, 0f), 0b0100);

			bool clash = MoonGeometry.TryFindClash(first, second, 0d, out int firstMoon, out int secondMoon, out Vector2 point);

			Assert.That(clash, Is.True);
			Assert.That(firstMoon, Is.EqualTo(0));
			Assert.That(secondMoon, Is.EqualTo(2));
			Assert.That(point.x, Is.EqualTo(1.7f).Within(1e-3f));
			Assert.That(point.y, Is.EqualTo(0f).Within(1e-3f));
		}

		[Test]
		public void TryFindClash_RejectsBodiesOutOfReach()
		{
			MoonRing first = Ring(Vector2.zero, 0b1111);
			MoonRing second = Ring(new Vector2(100f, 0f), 0b1111);

			bool clash = MoonGeometry.TryFindClash(first, second, 0d, out int firstMoon, out int secondMoon, out _);

			Assert.That(clash, Is.False);
			Assert.That(firstMoon, Is.EqualTo(-1));
			Assert.That(secondMoon, Is.EqualTo(-1));
		}

		[Test]
		public void TryFindClash_RejectsWhenOneSideHasNoMoons()
		{
			MoonRing first = Ring(Vector2.zero, 0b1111);
			MoonRing second = Ring(new Vector2(3.4f, 0f), 0);

			Assert.That(MoonGeometry.TryFindClash(first, second, 0d, out _, out _, out _), Is.False);
		}
	}
}
