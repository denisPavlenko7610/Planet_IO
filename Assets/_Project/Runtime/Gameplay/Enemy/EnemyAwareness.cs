using System.Collections.Generic;
using UnityEngine;

namespace PlanetIO
{
	internal sealed class EnemyAwareness
	{
		private const int NearbyColliderCapacity = 24;
		private const float FoodSearchRadius = 16f;
		private const float SeparationRadiusPerUnit = 2f;

		private readonly Collider2D[] _nearbyColliders = new Collider2D[NearbyColliderCapacity];
		private readonly List<FoodRecord> _foodRecords = new(128);
		private readonly ContactFilter2D _nonFoodFilter;

		public EnemyAwareness()
		{
			int foodMask = LayerMask.GetMask(Constants.FoodLayerName);
			ContactFilter2D nonFoodFilter = ContactFilter2D.noFilter;
			nonFoodFilter.SetLayerMask(~foodMask);
			_nonFoodFilter = nonFoodFilter;
		}

		public readonly record struct Surroundings(
			PlanetBody TargetPlanet,
			Vector2 HazardPosition,
			float HazardDistanceSquared,
			Vector2 SeparationForce
		);

		public Surroundings Scan(Enemy enemy, Vector2 position, Transform enemyTransform, float awarenessRadius)
		{
			int hitCount = Physics2D.OverlapCircle(position, awarenessRadius, _nonFoodFilter, _nearbyColliders);

			PlanetBody targetPlanet = null;
			Vector2 hazardPosition = default;
			Vector2 separationAccum = Vector2.zero;
			float targetDistanceSquared = float.PositiveInfinity;
			float hazardDistanceSquared = float.PositiveInfinity;
			float separationRadius = enemy.Capacity * SeparationRadiusPerUnit;
			float separationRadiusSquared = separationRadius * separationRadius;

			for (int index = 0; index < hitCount; index++)
			{
				Collider2D candidate = _nearbyColliders[index];
				if (candidate == null || candidate.transform == enemyTransform)
				{
					continue;
				}

				Vector2 candidatePosition = candidate.transform.position;
				float distanceSquared = (candidatePosition - position).sqrMagnitude;

				if (candidate.TryGetComponent(out PlanetBody otherPlanet))
				{
					if (otherPlanet.IsHiddenFromRivals ||
						otherPlanet is Player { IsDefeated: true } ||
						otherPlanet is Player { IsSpawnProtected: true })
					{
						continue;
					}

					if (otherPlanet.IsMoonThreat(position, enemy.BodyRadius, out Vector2 moonPosition))
					{
						hazardPosition = moonPosition;
						hazardDistanceSquared = 0f;
					}

					if (otherPlanet is Enemy && distanceSquared < separationRadiusSquared && distanceSquared > 0.001f)
					{
						Vector2 push = position - candidatePosition;
						float distance = Mathf.Sqrt(distanceSquared);
						separationAccum += push / (distance * Mathf.Max(distance, 0.3f));
					}

					bool candidateIsThreat = otherPlanet.CanDevour(enemy);
					bool targetIsThreat = targetPlanet != null && targetPlanet.CanDevour(enemy);
					bool preferred = candidateIsThreat != targetIsThreat
						? candidateIsThreat
						: distanceSquared < targetDistanceSquared;
					if (targetPlanet == null || preferred)
					{
						targetPlanet = otherPlanet;
						targetDistanceSquared = distanceSquared;
					}

					continue;
				}

				if (candidate.TryGetComponent(out Comet _) &&
					distanceSquared < hazardDistanceSquared)
				{
					hazardPosition = candidatePosition;
					hazardDistanceSquared = distanceSquared;
				}
			}

			return new Surroundings(targetPlanet, hazardPosition, hazardDistanceSquared, separationAccum);
		}

		public FoodRecord FindNearestFood(
			IFoodService foodService,
			Vector2 position,
			float awarenessRadius,
			ulong enemyId
		)
		{
			if (foodService == null)
			{
				return null;
			}

			foodService.Query(position, Mathf.Min(awarenessRadius, FoodSearchRadius), _foodRecords);
			FoodRecord nearestFood = null;
			float score = float.PositiveInfinity;
			foreach (FoodRecord food in _foodRecords)
			{
				if (food.IsMagnetImmuneFor(enemyId))
				{
					continue;
				}

				float candidate = (food.Position - position).sqrMagnitude / Mathf.Max(0.0001f, food.GetGrowth(1f));
				if (candidate < score)
				{
					score = candidate;
					nearestFood = food;
				}
			}

			return nearestFood;
		}
	}
}
