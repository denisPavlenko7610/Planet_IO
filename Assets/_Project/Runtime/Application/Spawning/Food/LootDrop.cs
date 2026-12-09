using System.Collections.Generic;
using UnityEngine;

namespace PlanetIO
{
	internal sealed class LootDrop : ILootDrop
	{
		private readonly FoodSpawner _spawner;
		private readonly List<ulong> _ids;
		private PendingPile _pending;
		private float _contribution;

		public LootDrop(FoodSpawner spawner, int count)
		{
			_spawner = spawner;
			_ids = new List<ulong>(count);
		}

		public void Add(FoodRecord food)
		{
			_ids.Add(food.Id);
		}

		public void Defer(PendingPile pile, float nutrition)
		{
			_pending = pile;
			_contribution = nutrition;
		}

		public void Discard()
		{
			foreach (ulong id in _ids)
			{
				FoodRecord food = _spawner.World.Find(id);
				if (food != null)
				{
					_spawner.Respawn(food);
				}
			}

			_ids.Clear();
			if (_pending == null)
			{
				return;
			}

			_pending.Nutrition = Mathf.Max(0f, _pending.Nutrition - _contribution);
			FoodRecord published = _spawner.World.Find(_pending.PublishedId);
			if (published != null)
			{
				if (_pending.Nutrition <= 0.000001f)
				{
					_spawner.Respawn(published);
				}
				else
				{
					published.SetNutrition(_pending.Nutrition);
					published.Capacity = FoodSpawner.DroppedSize(_pending.Nutrition);
				}
			}

			_pending = null;
		}
	}
}
