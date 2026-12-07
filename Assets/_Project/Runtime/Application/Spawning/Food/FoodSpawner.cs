using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using VContainer;
using Random = UnityEngine.Random;

namespace PlanetIO
{
	public sealed class FoodSpawner : MonoBehaviour, IFoodService, ILootSpawnService, IFoodFieldGuide, ICometFoodTrail
	{
		public const float LootMassFraction = CombatRules.LootMassFraction;
		private const float GoldenValueMultiplier = 8f;
		private const float LootValue = 2f;
		private const int MaximumBoostDrops = 2048;
		private const int MaximumLoot = 2048;

		[SerializeField] private float _goldenChance = 0.04f;
		[SerializeField] private FoodFieldSettings _fieldSettings = new();
		[SerializeField] private FoodSizeTiers _sizeTiers = new();

		private FoodFieldMap _fieldMap;
		private float _relocateTimer;
		private int _cometCount;
		private int _boostDropCount;
		private int _lootCount;
		private readonly PendingPiles _pendingBoost = new();
		private readonly PendingPiles _pendingLoot = new();
		private IObjectResolver _resolver;
		private IGameStateService _gameState;
		private FoodReplication _replication;
		private FoodWorld _world;
		private FoodViewRenderer _view;
		private NetworkManager _network;
		public FoodWorld World => _world?.Authoritative == true ? _world : _replication?.Replica.World;
		public bool IsReplicaReady => _world?.Authoritative == true || _replication?.Replica.Ready == true;
		public void MarkWorldReady() => _replication.MarkReady();

		[Inject] public void ConstructCometTrail(IObjectResolver resolver) => _resolver = resolver;

		public void Initialize(FoodPool configuration, NetworkManager network = null)
		{
			if (_world != null) return;
			NetworkManager manager = network != null ? network : NetworkManager.Singleton;
			_network = manager;
			_world = new FoodWorld(manager != null && manager.IsServer, WorldBounds.Area);
			if (_world.Authoritative)
			{
				Rect spawnArea = WorldBounds.Area;
				spawnArea = Rect.MinMaxRect(spawnArea.xMin + 2f, spawnArea.yMin + 2f, spawnArea.xMax - 2f, spawnArea.yMax - 2f);
				_fieldMap = new FoodFieldMap(spawnArea, configuration.Capacity, _fieldSettings, Random.Range(int.MinValue, int.MaxValue));
			}

			_replication = new FoodReplication(manager, _world.Authoritative ? _world : null);
			_replication.Replica.Eaten += ShowEffect;
			if (manager.IsClient && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
				_view = new FoodViewRenderer(configuration, SceneContainers.Get(SceneContainers.Food));
		}

		public FoodRecord CreateObject()
		{
			return PlaceAmbient(null, FoodFieldMap.NoCell);
		}

		private FoodRecord PlaceAmbient(FoodRecord food, int previousCell)
		{
			int cell = _fieldMap.Reserve(previousCell);
			bool golden = Random.value < _goldenChance;
			float size = golden ? _sizeTiers.ResolveGolden(Random.value) : _sizeTiers.Resolve(Random.value, Random.value);
			Vector2 position = _fieldMap.SamplePosition(cell);
			if (food == null)
			{
				food = _world.Create(position, size, (byte)Random.Range(0, FoodPool.Colors.Length));
			}
			else
			{
				_world.Renew(food);
				food.Capacity = size;
				food.Position = position;
			}

			_world.Configure(food, false, false, cell, 0f, golden ? GoldenValueMultiplier : 1f);

			return food;
		}

		public FoodRecord SpawnAt(Transform position, float nutrition)
		{
			if (position == null)
			{
				throw new ArgumentNullException(nameof(position));
			}

			Vector2 point = WorldBounds.Clamp(position.position);
			if (_boostDropCount >= MaximumBoostDrops || _pendingBoost.Count > 0)
			{
				_pendingBoost.Add(_fieldMap.CellOf(point), point, nutrition);

				return null;
			}

			return SpawnDropped(point, nutrition, false, _sizeTiers.ResolveDropped(Random.value));
		}

		public ILootDrop SpawnLoot(Vector2 position, float sourceCapacity)
		{
			return SpawnLoot(position, sourceCapacity, float.PositiveInfinity);
		}

		public ILootDrop SpawnLoot(Vector2 position, float sourceCapacity, float maximumSpread)
		{
			int count = Mathf.Min(GetLootItemCount(sourceCapacity), MaximumLoot - _lootCount);
			float nutrition = sourceCapacity * LootMassFraction;
			LootDrop drop = new(this, count);
			if (count == 0 || _pendingLoot.Count > 0)
			{
				Vector2 point = WorldBounds.Clamp(position);
				PendingPile pile = _pendingLoot.Add(_fieldMap.CellOf(point), point, nutrition);
				drop.Defer(pile, nutrition);

				return drop;
			}

			float amount = nutrition / count;
			float size = DroppedSize(amount);
			float spread = Mathf.Min(Mathf.Max(sourceCapacity * 1.5f, 0.6f), maximumSpread);
			float start = Random.Range(0f, 360f / count);
			for (int index = 0; index < count; index++)
			{
				float angle = (start + index * (360f / count)) * Mathf.Deg2Rad;
				Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (spread * Random.Range(0.5f, 1.2f));
				drop.Add(SpawnDropped(WorldBounds.Clamp(position + offset), amount, true, size));
			}

			return drop;
		}

		private FoodRecord SpawnDropped(Vector2 position, float nutrition, bool loot, float size)
		{
			FoodRecord food = _world.Create(position, size, (byte)Random.Range(0, FoodPool.Colors.Length));
			_world.Configure(food, true, false, FoodFieldMap.NoCell, nutrition, loot ? LootValue : 1f);
			if (loot)
			{
				_lootCount++;
			}
			else
			{
				_boostDropCount++;
			}

			return food;
		}

		private static float DroppedSize(float nutrition) => Mathf.Clamp(0.7f + nutrition * 10f, 0.7f, 1.6f);

		public static int GetLootItemCount(float capacity) => Mathf.Clamp(Mathf.RoundToInt(capacity * 20f), 4, 30);

		public void Query(Vector2 position, float radius, List<FoodRecord> result) => World.Query(position, radius, result);

		public bool TryGetFieldTarget(Vector2 from, float distance, out Vector2 target)
		{
			if (_fieldMap != null)
			{
				return _fieldMap.TryGetFieldTarget(from, distance, out target);
			}

			target = default;

			return false;
		}

		public void SetBlackHole(Vector2 position, float radius)
		{
			if (_world?.Authoritative == true)
			{
				_world.SetExclusion(position, radius);
			}
		}

		public void Respawn(FoodRecord food)
		{
			if (food == null || !food.Active)
			{
				return;
			}

			if (food.IsDropped)
			{
				if (food.ValueMultiplier == LootValue)
				{
					_lootCount--;
				}
				else
				{
					_boostDropCount--;
				}

				_world.Remove(food);

				return;
			}

			if (food.IsCometTrail)
			{
				_cometCount--;
				_world.Remove(food);

				return;
			}

			int previous = food.DensityCell;
			_fieldMap.Release(previous);
			PlaceAmbient(food, previous);
		}

		public bool TryLeaveCometFood(Vector2 position)
		{
			if (!CometRules.CanLeaveFood(_cometCount, position))
			{
				return false;
			}

			float size = _sizeTiers.Resolve(1f, Random.value);
			FoodRecord food = _world.Create(position, size, (byte)Random.Range(0, FoodPool.Colors.Length));
			_world.Configure(food, false, true, FoodFieldMap.NoCell, 0f, 1f);
			_cometCount++;

			return true;
		}

		public void PlayEatenEffect(FoodRecord food)
		{
			_world.RequireAuthority();
			FoodEatEvent effect = new(food.Position, food.Capacity, food.Flavor, food.ValueMultiplier > 1f);
			_replication.QueueEffect(effect);
			if (_network.IsClient) ShowEffect(effect);
		}

		internal static void ShowEffect(FoodEatEvent effect)
		{
			if (!ViewBounds.IsVisible(effect.Position, 1f)) return;
			Color color = effect.Golden ? new Color(1f, 0.82f, 0.25f) : FoodPool.Colors[effect.Flavor % FoodPool.Colors.Length];
			GameVfx.Eat(effect.Position, color, effect.Size * FoodViewScale.Factor);
		}

		private void Update()
		{
			if (_world == null) return;
			if (_world.Authoritative)
			{
				if (_resolver != null) _gameState ??= _resolver.Resolve<IGameStateService>();
				if (_gameState?.IsGameplayActive == true)
				{
					_world.Advance(Time.deltaTime);
					PublishPending(_pendingBoost, _boostDropCount, MaximumBoostDrops, false);
					PublishPending(_pendingLoot, _lootCount, MaximumLoot, true);
					_relocateTimer += Time.deltaTime;
					if (_fieldSettings.RelocateInterval > 0f && _relocateTimer >= _fieldSettings.RelocateInterval)
					{ _relocateTimer = 0f; _fieldMap.RelocateField(); }
				}
			}

			_replication.Tick(Time.unscaledDeltaTime);
		}

		private void LateUpdate() => _view?.Render(World, Time.deltaTime);
		private void OnDestroy()
		{
			if (_replication != null)
			{
				_replication.Replica.Eaten -= ShowEffect;
				_replication.Dispose();
			}

			_view?.Dispose();
		}

		private void PublishPending(PendingPiles pending, int count, int limit, bool loot)
		{
			while (count < limit && pending.TryTake(out PendingPile pile))
			{
				if (pile.Nutrition <= 0f)
				{
					continue;
				}

				pile.PublishedId = SpawnDropped(pile.Position, pile.Nutrition, loot, DroppedSize(pile.Nutrition)).Id;
				count++;
			}
		}

		private sealed class PendingPile
		{
			public Vector2 Position { get; }
			public float Nutrition { get; set; }
			public ulong PublishedId { get; set; }

			public PendingPile(Vector2 position)
			{
				Position = position;
			}
		}

		private sealed class PendingPiles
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

		private sealed class LootDrop : ILootDrop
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

			public void Add(FoodRecord food) => _ids.Add(food.Id);

			public void Defer(PendingPile pile, float nutrition)
			{
				_pending = pile;
				_contribution = nutrition;
			}

			public void Discard()
			{
				foreach (ulong id in _ids)
				{
					FoodRecord food = _spawner._world.Find(id);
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
				FoodRecord published = _spawner._world.Find(_pending.PublishedId);
				if (published != null)
				{
					if (_pending.Nutrition <= 0.000001f)
					{
						_spawner.Respawn(published);
					}
					else
					{
						published.SetNutrition(_pending.Nutrition);
						published.Capacity = DroppedSize(_pending.Nutrition);
					}
				}

				_pending = null;
			}
		}
	}
}
