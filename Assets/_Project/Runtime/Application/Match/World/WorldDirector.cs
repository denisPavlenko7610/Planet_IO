using System;
using System.Collections.Generic;
using PlanetIO.Pooling;
using Unity.Netcode;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO
{
	public sealed class WorldDirector : IWorldEvents, ITickable, IDisposable
	{
		private const float ServerStepSeconds = 0.1f;
		private const int MeteorCometCount = 12;
		private const float MeteorStagger = 6f;
		private const float WormholeHitFactor = 0.3f;
		private const float BlackHoleHitFactor = 0.5f;
		private const float LootMassFraction = CombatRules.LootMassFraction;

		private readonly NetworkManager _networkManager;
		private readonly NetworkWorldReadyState _worldReady;
		private readonly ObjectPool<Comet> _comets;
		private readonly PlanetDirectory _arena;
		private readonly ILootSpawnService _loot;
		private readonly FoodSpawner _food;
		private readonly IGameStateService _gameState;
		private readonly IAnalyticsService _analytics;
		private readonly List<CometMovement> _launched = new();
		private readonly HashSet<ulong> _blackHoleVictims = new();
		private readonly Dictionary<ulong, double> _portalReady = new();
		private readonly List<ulong> _expiredPortals = new();
		private WorldFeatureView _view;
		private WorldEventPhase _phase;
		private CosmicEvent _event;
		private int _activeIndex = -1;
		private int _seed;
		private float _serverTimer;
		private float _absorbedMass;
		private float _lootScale = 1f;
		private Vector2 _portalA;
		private Vector2 _portalB;
		private bool _mapBuilt;
		private bool _disposed;

		public WorldDirector(
			NetworkManager networkManager,
			NetworkWorldReadyState worldReady,
			ObjectPool<Comet> comets,
			PlanetDirectory arena,
			ILootSpawnService loot,
			FoodSpawner food,
			IGameStateService gameState,
			IAnalyticsService analytics)
		{
			_arena = arena;
			_networkManager = networkManager ?? throw new ArgumentNullException(nameof(networkManager));
			_worldReady = worldReady ?? throw new ArgumentNullException(nameof(worldReady));
			_comets = comets ?? throw new ArgumentNullException(nameof(comets));
			_loot = loot ?? throw new ArgumentNullException(nameof(loot));
			_food = food ?? throw new ArgumentNullException(nameof(food));
			_gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
			_analytics = analytics ?? throw new ArgumentNullException(nameof(analytics));
		}

		public event Action<CosmicEventType> Warned;
		public event Action<CosmicEventType> Started;
		public event Action<CosmicEventType> Ended;

		public DailyModifier Modifier { get; private set; }

		public bool HasMarker => _phase != WorldEventPhase.Idle;

		public CosmicEventType MarkerType => _phase != WorldEventPhase.Idle ? _event.Type : CosmicEventType.None;

		public Vector2 MarkerPosition => _phase != WorldEventPhase.Idle ? _event.PositionAt(OrbitClock.Now) : Vector2.zero;

		public void Dispose()
		{
			_disposed = true;
			_mapBuilt = false;
			MapFeatureField.Reset();
			_food.SetBlackHole(Vector2.zero, 0f);
			_view?.Dispose();
			_view = null;
		}

		public void Tick()
		{
			if (_disposed)
			{
				return;
			}

			if (!_mapBuilt)
			{
				if (!_worldReady.IsReady)
				{
					return;
				}

				BuildWorld(_worldReady.WorldDay);
			}

			double now = OrbitClock.Now;
			if (_gameState.IsGameplayActive)
			{
				UpdatePhase(now);
			}

			UpdateAnchor(now);
			UpdateVisuals(now);

			if (!_networkManager.IsServer || !_gameState.IsGameplayActive)
			{
				return;
			}

			_serverTimer += Time.deltaTime;
			if (_serverTimer >= ServerStepSeconds)
			{
				_serverTimer = 0f;
				ServerStep(now);
			}
		}

		private void BuildWorld(int day)
		{
			_seed = WorldSeedRules.FromDay(day);
			Modifier = DailyModifierRules.ForDay(day);
			_lootScale = DailyModifierRules.LootScale(Modifier);

			MapFeatureField.Reset();
			MapFeatureField.GravityScale = DailyModifierRules.GravityScale(Modifier);
			BuildMap();
			_mapBuilt = true;
		}

		private void BuildMap()
		{
			Vector2[] stars = new Vector2[MapFeatureRules.StarCount];
			MapFeatureRules.Stars(_seed, stars);
			for (int index = 0; index < stars.Length; index++)
			{
				MapFeatureField.SetAnchor(
					index,
					new MapFeatureField.Anchor(
						stars[index],
						MapFeatureRules.StarRadius,
						MapFeatureRules.StarZoneRadius,
						MapFeatureRules.StarStrength));
			}

			MapDisc[] nebulae = new MapDisc[MapFeatureRules.NebulaCount];
			MapFeatureRules.Nebulae(_seed, nebulae);
			MapFeatureField.SetNebulae(nebulae);

			MapFeatureRules.Wormholes(_seed, out _portalA, out _portalB);
			_view = new WorldFeatureView(stars, nebulae, _portalA, _portalB);
		}

		private void UpdatePhase(double now)
		{
			bool found = CosmicEventRules.TryFindActive(_seed, now, out CosmicEvent current);

			if (found && current.Index != _activeIndex)
			{
				if (_phase != WorldEventPhase.Idle)
				{
					FinishEvent();
				}

				_activeIndex = current.Index;
				_event = current;
				_phase = WorldEventPhase.Warning;
				Warned?.Invoke(current.Type);
			}

			if (_phase == WorldEventPhase.Warning && now >= _event.StartTime)
			{
				_phase = WorldEventPhase.Active;
				BeginEvent();
			}

			if (!found && _phase != WorldEventPhase.Idle)
			{
				FinishEvent();
			}
		}

		private void BeginEvent()
		{
			Started?.Invoke(_event.Type);
			_analytics.Track(AnalyticsEvents.EventStart, ("event_id", (int)_event.Type));

			if (!_networkManager.IsServer)
			{
				return;
			}

			_blackHoleVictims.Clear();
			_absorbedMass = 0f;
			if (_event.Type == CosmicEventType.MeteorShower)
			{
				LaunchMeteors();
			}
		}

		private void FinishEvent()
		{
			CosmicEventType type = _event.Type;
			if (_networkManager.IsServer)
			{
				ServerFinish();
			}

			if (type == CosmicEventType.Supernova)
			{
				GameVfx.Death(_event.Position, new Color(1f, 0.85f, 0.3f), 2f);
			}

			_phase = WorldEventPhase.Idle;
			_activeIndex = -1;
			Ended?.Invoke(type);
		}

		private void UpdateAnchor(double now)
		{
			if (_phase == WorldEventPhase.Active && _event.Type == CosmicEventType.BlackHole)
			{
				Vector2 position = _event.PositionAt(now);
				MapFeatureField.SetAnchor(
					MapFeatureField.BlackHoleSlot,
					new MapFeatureField.Anchor(
						position,
						CosmicEventRules.BlackHoleRadius,
						CosmicEventRules.BlackHoleZoneRadius,
						CosmicEventRules.BlackHoleStrength));
				_food.SetBlackHole(position, CosmicEventRules.BlackHoleRadius);

				return;
			}

			MapFeatureField.ClearAnchor(MapFeatureField.BlackHoleSlot);
			_food.SetBlackHole(Vector2.zero, 0f);
		}

		private void UpdateVisuals(double now)
		{
			_view?.Update(now, _phase, _event);
		}

		private void ServerStep(double now)
		{
			if (_phase == WorldEventPhase.Active && _event.Type == CosmicEventType.BlackHole)
			{
				DamageInsideBlackHole(now);
			}

			UpdateWormholes(now);
			PrunePortalCooldowns(now);
		}

		private void PrunePortalCooldowns(double now)
		{
			if (_portalReady.Count == 0)
			{
				return;
			}

			_expiredPortals.Clear();
			foreach (KeyValuePair<ulong, double> entry in _portalReady)
			{
				if (now >= entry.Value)
				{
					_expiredPortals.Add(entry.Key);
				}
			}

			for (int index = 0; index < _expiredPortals.Count; index++)
			{
				_portalReady.Remove(_expiredPortals[index]);
			}
		}

		private void DamageInsideBlackHole(double now)
		{
			Vector2 center = _event.PositionAt(now);
			IReadOnlyList<PlanetBody> planets = _arena.All;
			for (int index = 0; index < planets.Count; index++)
			{
				PlanetBody planet = planets[index];
				if (!IsAlive(planet) || _blackHoleVictims.Contains(planet.NetworkObjectId))
				{
					continue;
				}

				float reach = CosmicEventRules.BlackHoleRadius + planet.BodyRadius * BlackHoleHitFactor;
				if (((Vector2)planet.transform.position - center).sqrMagnitude > reach * reach)
				{
					continue;
				}

				if (planet.TryApplyHazard(CosmicEventRules.BlackHoleMassFraction, out float dealt))
				{
					_blackHoleVictims.Add(planet.NetworkObjectId);
					_absorbedMass += dealt;
				}
			}
		}

		private void UpdateWormholes(double now)
		{
			IReadOnlyList<PlanetBody> planets = _arena.All;
			for (int index = 0; index < planets.Count; index++)
			{
				PlanetBody planet = planets[index];
				if (!IsAlive(planet))
				{
					continue;
				}

				ulong id = planet.NetworkObjectId;
				if (_portalReady.TryGetValue(id, out double readyAt) && now < readyAt)
				{
					continue;
				}

				Vector2 position = planet.transform.position;
				float reach = MapFeatureRules.WormholeRadius + planet.BodyRadius * WormholeHitFactor;
				if ((position - _portalA).sqrMagnitude <= reach * reach)
				{
					Teleport(planet, _portalA, _portalB, now);
				}
				else if ((position - _portalB).sqrMagnitude <= reach * reach)
				{
					Teleport(planet, _portalB, _portalA, now);
				}
			}
		}

		private void Teleport(PlanetBody planet, Vector2 entrance, Vector2 exit, double now)
		{
			Vector2 direction = Constants.NormalizedOrRight((Vector2)planet.transform.position - entrance);
			Vector2 target = exit + direction * (MapFeatureRules.WormholeExitOffset + planet.BodyRadius);
			_portalReady[planet.NetworkObjectId] = now + MapFeatureRules.WormholeCooldownSeconds;
			planet.Teleport(WorldBounds.Clamp(target));
		}

		private void LaunchMeteors()
		{
			IReadOnlyList<Comet> pool = _comets.Created;
			int count = Mathf.Min(MeteorCometCount, pool.Count);
			Vector2 direction = _event.Direction;
			Vector2 perpendicular = new(-direction.y, direction.x);
			float travel = (float)(_event.Speed * _event.DurationSeconds);
			float laneWidth = CosmicEventRules.MeteorBandHalfWidth * 2f / Mathf.Max(1, count);

			_launched.Clear();
			int lane = 0;
			for (int index = 0; index < pool.Count && lane < count; index++)
			{
				Comet comet = pool[index];
				if (comet == null || !comet.isActiveAndEnabled || !comet.IsSpawned ||
					!comet.TryGetComponent(out CometMovement movement))
				{
					continue;
				}

				float offset = (lane - (count - 1) * 0.5f) * laneWidth;
				Vector2 start = _event.Position - direction * (travel * 0.5f)
								+ perpendicular * offset
								- direction * (lane * MeteorStagger);
				movement.Launch(start, direction, _event.Speed + UnityEngine.Random.Range(-1f, 1f));
				_launched.Add(movement);
				lane++;
			}
		}

		private void ServerFinish()
		{
			switch (_event.Type)
			{
				case CosmicEventType.MeteorShower:
					foreach (CometMovement movement in _launched)
					{
						if (movement != null)
						{
							movement.Randomize();
						}
					}

					_launched.Clear();
					DropLootAlongBand();
					break;

				case CosmicEventType.Supernova:
					DropSupernovaLoot();
					break;

				case CosmicEventType.BlackHole:
					DropBlackHoleLoot();
					break;
			}
		}

		private void DropBlackHoleLoot()
		{
			const int piles = 4;
			const float spread = 1f;
			Vector2 exit = _event.PositionAt(_event.EndTime);
			float sourcePerPile = Mathf.Max(0.3f, _absorbedMass) * _lootScale / (LootMassFraction * piles);
			float radius = CosmicEventRules.BlackHoleRadius + 3f;

			for (int index = 0; index < piles; index++)
			{
				float angle = (index + 0.5f) * (Mathf.PI * 2f / piles);
				Vector2 point = exit + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
				_food.SpawnLoot(point, sourcePerPile, spread);
			}
		}

		private void DropLootAlongBand()
		{
			Vector2 direction = _event.Direction;
			for (int index = -2; index <= 2; index++)
			{
				Vector2 point = _event.Position + direction * (index * 35f);
				_loot.SpawnLoot(WorldBounds.Clamp(point), 0.8f * _lootScale);
			}
		}

		private void DropSupernovaLoot()
		{
			const int piles = 4;
			for (int index = 0; index < piles; index++)
			{
				float angle = index * (360f / piles) * Mathf.Deg2Rad;
				Vector2 point = _event.Position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 6f;
				_loot.SpawnLoot(WorldBounds.Clamp(point), 2f * _lootScale);
			}
		}

		private static bool IsAlive(PlanetBody planet)
		{
			return planet != null && planet.isActiveAndEnabled && planet.IsSpawned && planet.AreMoonsVisible;
		}
	}
}
