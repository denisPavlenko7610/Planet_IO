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
		private readonly List<FoodRecord> _blackHoleFood = new(64);
		private bool _simulationActive;
		private FoodReplication _replication;
		private FoodWorld _world;
		private FoodViewRenderer _view;
		private FoodVisualCatalog _visuals;
		private NetworkManager _network;

		public FoodWorld World => _world?.Authoritative == true ? _world : _replication?.Replica.World;

		public bool IsReplicaReady => _world?.Authoritative == true || _replication?.Replica.Ready == true;

		[Inject]
		public void ConstructVisuals(FoodVisualCatalog visuals)
		{
			_visuals = visuals;
		}

		public void MarkWorldReady()
		{
			_replication.MarkReady();
		}

		public void SetSimulationActive(bool active)
		{
			_simulationActive = active;
		}

		public void Initialize(FoodPool configuration, NetworkManager network = null)
		{
			if (_world != null)
			{
				return;
			}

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
			{
				_view = new FoodViewRenderer(_visuals, SceneContainers.Get(SceneContainers.Food));
			}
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

		public FoodRecord SpawnBoostDrop(Vector2 position, float nutrition, ulong dropperId)
		{
			_world.RequireAuthority();
			if (!(nutrition > 0f) || float.IsInfinity(nutrition) || float.IsNaN(position.x) || float.IsNaN(position.y))
			{
				return null;
			}

			Vector2 point = WorldBounds.Clamp(position);
			float immuneUntil = _world.Clock + FoodMagnetRules.OwnDropGraceSeconds;
			if (_boostDropCount >= MaximumBoostDrops || _pendingBoost.Count > 0)
			{
				_pendingBoost.Add(_fieldMap.CellOf(point), point, nutrition, dropperId, immuneUntil);

				return null;
			}

			FoodRecord food = SpawnDropped(point, nutrition, false, _sizeTiers.ResolveDropped(Random.value));
			AssignDropper(food, dropperId, immuneUntil);

			return food;
		}

		private void AssignDropper(FoodRecord food, ulong dropperId, float immuneUntil)
		{
			if (dropperId == PendingPile.NoDropper)
			{
				return;
			}

			food.SetDropper(dropperId, immuneUntil - _world.Clock);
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

		internal static float DroppedSize(float nutrition) => Mathf.Clamp(0.7f + nutrition * 10f, 0.7f, 1.6f);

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

		public void AbsorbFoodInsideBlackHole(Vector2 position, float radius)
		{
			if (_world?.Authoritative == true)
			{
				_world.Query(position, radius, _blackHoleFood);
				foreach (FoodRecord food in _blackHoleFood)
				{
					Respawn(food);
				}

				_blackHoleFood.Clear();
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
			if (_network.IsClient)
			{
				ShowEffect(effect);
			}
		}

		internal static void ShowEffect(FoodEatEvent effect)
		{
			if (!ViewBounds.IsVisible(effect.Position, 1f))
			{
				return;
			}

			Color color = effect.Golden ? new Color(1f, 0.82f, 0.25f) : FoodPool.Colors[effect.Flavor % FoodPool.Colors.Length];
			GameVfx.Eat(effect.Position, color, effect.Size * FoodViewScale.Factor);
		}

		private void Update()
		{
			if (_world == null)
			{
				return;
			}

			if (_world.Authoritative)
			{
				if (_simulationActive)
				{
					_world.Advance(Time.deltaTime);
					PublishPending(_pendingBoost, _boostDropCount, MaximumBoostDrops, false);
					PublishPending(_pendingLoot, _lootCount, MaximumLoot, true);
					_relocateTimer += Time.deltaTime;
					if (_fieldSettings.RelocateInterval > 0f && _relocateTimer >= _fieldSettings.RelocateInterval)
					{
						_relocateTimer = 0f;
						_fieldMap.RelocateField();
					}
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

				FoodRecord food = SpawnDropped(pile.Position, pile.Nutrition, loot, DroppedSize(pile.Nutrition));
				AssignDropper(food, pile.DropperId, pile.ImmuneUntil);
				pile.PublishedId = food.Id;
				count++;
			}
		}
	}
}
