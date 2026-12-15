using System.Collections.Generic;
using UnityEngine;

namespace PlanetIO.Tests
{
	internal sealed class FoodServiceStub : IFoodService
	{
		public FoodWorld World { get; } = new(true, WorldBounds.Area);
		public void Query(Vector2 position, float radius, List<FoodRecord> result) => World.Query(position, radius, result);
		public void Respawn(FoodRecord food) => World.Remove(food);
		public FoodRecord SpawnBoostDrop(Vector2 position, float nutrition, ulong dropperId)
		{
			FoodRecord record = World.Create(position, 0.2f);
			record.SetNutrition(nutrition);
			record.SetDropper(dropperId, FoodMagnetRules.OwnDropGraceSeconds);

			return record;
		}

		public void PlayEatenEffect(FoodRecord food) { }
	}
}
