using System.Collections.Generic;
using UnityEngine;

namespace PlanetIO
{
	public sealed class PendingPiles
	{
		private readonly Dictionary<(int Sector, ulong Dropper), PendingPile> _byKey = new();
		private readonly Queue<(int Sector, ulong Dropper)> _order = new();

		public int Count => _order.Count;

		public float TotalNutrition
		{
			get
			{
				float total = 0f;
				foreach (PendingPile pile in _byKey.Values)
				{
					total += pile.Nutrition;
				}

				return total;
			}
		}

		public PendingPile Add(int sector, Vector2 position, float nutrition)
		{
			return Add(sector, position, nutrition, PendingPile.NoDropper, 0f);
		}

		public PendingPile Add(int sector, Vector2 position, float nutrition, ulong dropperId, float immuneUntil)
		{
			(int, ulong) key = (sector, dropperId);
			if (!_byKey.TryGetValue(key, out PendingPile pile))
			{
				pile = new PendingPile(position, dropperId, immuneUntil);
				_byKey.Add(key, pile);
				_order.Enqueue(key);
			}
			else
			{
				pile.ExtendImmunity(immuneUntil);
			}

			pile.Nutrition += nutrition > 0f && !float.IsInfinity(nutrition) ? nutrition : 0f;

			return pile;
		}

		public bool TryTake(out PendingPile pile)
		{
			pile = null;

			return _order.TryDequeue(out (int, ulong) key) && _byKey.Remove(key, out pile);
		}
	}
}
