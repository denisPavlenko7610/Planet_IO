using UnityEngine;

namespace PlanetIO
{
	public interface IPlayerRegistry
	{
		int Count { get; }
		Player LocalPlayer { get; }
		bool IsAnyPlayerWithinDistance(Vector2 position, float maxDistance);
	}
}
