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
		public void Add_KeepsDroppersOfTheSameSectorApart()
		{
			PendingPiles piles = new();

			PendingPile first = piles.Add(4, Vector2.zero, 0.2f, 11UL, 3f);
			PendingPile second = piles.Add(4, Vector2.zero, 0.3f, 12UL, 3f);
			PendingPile again = piles.Add(4, Vector2.zero, 0.1f, 11UL, 5f);

			Assert.That(second, Is.Not.SameAs(first));
			Assert.That(again, Is.SameAs(first));
			Assert.That(first.DropperId, Is.EqualTo(11UL));
			Assert.That(second.DropperId, Is.EqualTo(12UL));
			Assert.That(first.Nutrition, Is.EqualTo(0.3f).Within(1e-6f));
			Assert.That(second.Nutrition, Is.EqualTo(0.3f).Within(1e-6f));
			Assert.That(first.ImmuneUntil, Is.EqualTo(5f));
			Assert.That(piles.Count, Is.EqualTo(2));
		}

		[Test]
		public void Add_KeepsTheTotalNutritionAcrossDroppersAndLoot()
		{
			PendingPiles piles = new();
			piles.Add(1, Vector2.zero, 0.25f, 1UL, 0f);
			piles.Add(1, Vector2.zero, 0.5f, 2UL, 0f);
			piles.Add(1, Vector2.zero, 0.75f);
			piles.Add(2, Vector2.one, 0.5f, 1UL, 0f);

			Assert.That(piles.TotalNutrition, Is.EqualTo(2f).Within(1e-6f));

			float taken = 0f;
			while (piles.TryTake(out PendingPile pile))
			{
				taken += pile.Nutrition;
			}

			Assert.That(taken, Is.EqualTo(2f).Within(1e-6f));
		}

		[Test]
		public void Add_IgnoresInvalidNutrition()
		{
			PendingPiles piles = new();
			PendingPile pile = piles.Add(1, Vector2.zero, 0.5f);

			piles.Add(1, Vector2.zero, float.NaN);
			piles.Add(1, Vector2.zero, float.PositiveInfinity);
			piles.Add(1, Vector2.zero, -1f);

			Assert.That(pile.Nutrition, Is.EqualTo(0.5f));
			Assert.That(pile.HasDropper, Is.False);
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
