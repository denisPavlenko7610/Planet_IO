using System;
using System.Threading;
using PlanetIO.Pooling;
using UnityEngine;

namespace PlanetIO
{
	public sealed class MatchWorldInitializer
	{
		private readonly FoodSpawner _foodSpawner;
		private readonly CometSpawner _cometSpawner;
		private readonly EnemySpawner _enemySpawner;
		private readonly FoodPool _foodsPool;
		private readonly ObjectPool<Comet> _cometsPool;
		private readonly ObjectPool<Enemy> _enemyPool;
		private readonly NetworkWorldReadyState _worldReadyState;

		public MatchWorldInitializer(
			FoodSpawner foodSpawner,
			CometSpawner cometSpawner,
			EnemySpawner enemySpawner,
			FoodPool foodsPool,
			ObjectPool<Comet> cometsPool,
			ObjectPool<Enemy> enemyPool,
			NetworkWorldReadyState worldReadyState)
		{
			_foodSpawner = foodSpawner ?? throw new ArgumentNullException(nameof(foodSpawner));
			_cometSpawner = cometSpawner ?? throw new ArgumentNullException(nameof(cometSpawner));
			_enemySpawner = enemySpawner ?? throw new ArgumentNullException(nameof(enemySpawner));
			_foodsPool = foodsPool ?? throw new ArgumentNullException(nameof(foodsPool));
			_cometsPool = cometsPool ?? throw new ArgumentNullException(nameof(cometsPool));
			_enemyPool = enemyPool ?? throw new ArgumentNullException(nameof(enemyPool));
			_worldReadyState = worldReadyState ?? throw new ArgumentNullException(nameof(worldReadyState));
		}

		public async Awaitable<bool> InitializeAsync(Func<bool> canInitialize, CancellationToken cancellation)
		{
			if (!canInitialize())
			{
				return false;
			}

			_cometSpawner.Initialize(_cometsPool);
			_enemySpawner.Initialize(_enemyPool);

			if (!await SpawnAsync(canInitialize, cancellation) || !canInitialize())
			{
				return false;
			}

			_foodSpawner.MarkWorldReady();
			_worldReadyState.MarkReady(WorldSeedRules.DayNumber(DateTime.UtcNow));

			return true;
		}

		private async Awaitable<bool> SpawnAsync(Func<bool> canInitialize, CancellationToken cancellation)
		{
			const int spawnBatchSize = 20;
			int pointsCount = _foodsPool.Capacity;
			int cometsCount = _cometsPool.Capacity;
			int enemiesCount = _enemyPool.Capacity;
			int maxCount = Mathf.Max(pointsCount, cometsCount, enemiesCount);

			for (int i = 0; i < maxCount; i++)
			{
				cancellation.ThrowIfCancellationRequested();

				if (!canInitialize())
				{
					return false;
				}

				if (i < pointsCount)
				{
					_foodSpawner.CreateObject();
				}

				if (i < cometsCount)
				{
					_cometSpawner.CreateObject();
				}

				if (i < enemiesCount)
				{
					_enemySpawner.CreateObject();
				}

				if (i % spawnBatchSize == spawnBatchSize - 1)
				{
					await Awaitable.NextFrameAsync(cancellation);
				}
			}

			return true;
		}
	}
}
