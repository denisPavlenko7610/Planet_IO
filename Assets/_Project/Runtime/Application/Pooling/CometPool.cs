using System.Collections.Generic;

namespace PlanetIO
{
	public sealed class CometPool : ObjectPool<Comet>
	{
		protected override IReadOnlyList<Comet> SelectPrefabs(ActorPrefabCatalog actors) => actors.Comets;
	}
}
