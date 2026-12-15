using UnityEngine;

namespace PlanetIO
{
	public sealed class PendingPile
	{
		public const ulong NoDropper = ulong.MaxValue;

		public PendingPile(Vector2 position, ulong dropperId = NoDropper, float immuneUntil = 0f)
		{
			Position = position;
			DropperId = dropperId;
			ImmuneUntil = immuneUntil;
		}

		public Vector2 Position { get; }

		public ulong DropperId { get; }

		public float ImmuneUntil { get; private set; }

		public bool HasDropper => DropperId != NoDropper;

		public float Nutrition { get; set; }

		public ulong PublishedId { get; set; }

		internal void ExtendImmunity(float immuneUntil)
		{
			ImmuneUntil = Mathf.Max(ImmuneUntil, immuneUntil);
		}
	}
}
