using System.Collections.Generic;
using UnityEngine;

namespace PlanetIO
{
	public sealed class PendingPiles
	{
		private readonly Dictionary<int, PendingPile> _bySector = new();
		private readonly Queue<int> _sectors = new();

		public int Count => _sectors.Count;

		public PendingPile Add(int sector, Vector2 position, float nutrition)
		{
			if (!_bySector.TryGetValue(sector, out PendingPile pile))
			{
				pile = new PendingPile(position);
				_bySector.Add(sector, pile);
				_sectors.Enqueue(sector);
			}

			pile.Nutrition += nutrition;

			return pile;
		}

		public bool TryTake(out PendingPile pile)
		{
			pile = null;

			return _sectors.TryDequeue(out int sector) && _bySector.Remove(sector, out pile);
		}
	}
}
