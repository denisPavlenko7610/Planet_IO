using UnityEngine;

namespace PlanetIO
{
	public sealed class PendingPile
	{
		public PendingPile(Vector2 position)
		{
			Position = position;
		}

		public Vector2 Position { get; }

		public float Nutrition { get; set; }

		public ulong PublishedId { get; set; }
	}
}
