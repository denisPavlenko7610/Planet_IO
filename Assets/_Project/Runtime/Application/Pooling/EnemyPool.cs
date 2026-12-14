using System.Collections.Generic;

namespace PlanetIO
{
	public sealed class EnemyPool : ObjectPool<Enemy>
	{
		public const int MinimumOpponentCount = 10;

		protected override int MinimumCapacity => MinimumOpponentCount;

		protected override IReadOnlyList<Enemy> SelectPrefabs(ActorPrefabCatalog actors) => actors.Enemies;
	}
}
