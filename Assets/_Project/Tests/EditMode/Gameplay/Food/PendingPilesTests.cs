using NUnit.Framework;
using UnityEngine;

namespace PlanetIO.Tests
{
	public sealed class PendingPilesTests
	{
		[Test]
		public void Add_MergesNutritionInTheSameSectorAndKeepsTheFirstPosition()
		{
			PendingPiles piles = new();

			PendingPile first = piles.Add(7, new Vector2(1f, 2f), 0.25f);
			PendingPile second = piles.Add(7, new Vector2(9f, 9f), 0.5f);

			Assert.That(second, Is.SameAs(first));
			Assert.That(first.Nutrition, Is.EqualTo(0.75f).Within(1e-6f));
			Assert.That(first.Position, Is.EqualTo(new Vector2(1f, 2f)));
			Assert.That(piles.Count, Is.EqualTo(1));
		}

		[Test]
		public void TryTake_ReturnsPilesInTheOrderTheirSectorsFirstAppeared()
		{
			PendingPiles piles = new();
			piles.Add(3, Vector2.zero, 1f);
			piles.Add(5, Vector2.one, 2f);
			piles.Add(3, Vector2.zero, 1f);

			Assert.That(piles.TryTake(out PendingPile first), Is.True);
			Assert.That(piles.TryTake(out PendingPile second), Is.True);

			Assert.That(first.Nutrition, Is.EqualTo(2f));
			Assert.That(second.Nutrition, Is.EqualTo(2f));
			Assert.That(second.Position, Is.EqualTo(Vector2.one));
			Assert.That(piles.Count, Is.Zero);
		}

		[Test]
		public void TryTake_OnEmptyPilesReturnsFalse()
		{
			PendingPiles piles = new();

			Assert.That(piles.TryTake(out PendingPile pile), Is.False);
			Assert.That(pile, Is.Null);
		}

		[Test]
		public void Add_AfterATakeStartsAFreshPileForThatSector()
		{
			PendingPiles piles = new();
			PendingPile original = piles.Add(1, Vector2.zero, 1f);
			piles.TryTake(out _);

			PendingPile fresh = piles.Add(1, Vector2.up, 0.5f);

			Assert.That(fresh, Is.Not.SameAs(original));
			Assert.That(fresh.Nutrition, Is.EqualTo(0.5f));
			Assert.That(piles.Count, Is.EqualTo(1));
		}
	}
}
