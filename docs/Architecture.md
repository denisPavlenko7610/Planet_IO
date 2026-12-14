# Architecture

Planet IO is a Unity 7 project built on Netcode for GameObjects (NGO), UGS Multiplayer Sessions with Relay and
VContainer. This page describes the layers, who may reference whom, and how the pieces are composed at runtime.
The design source of truth is [GDD.md](GDD.md).

## Layers

| Assembly                  | Holds                                                                                          | May reference                          |
|---------------------------|------------------------------------------------------------------------------------------------|----------------------------------------|
| `PlanetIO.Core`           | Pure rules (movement, size, food, bots, perks, world seeds), contracts (`I*Service`), enums     | `RD.Settings` only                     |
| `PlanetIO.Gameplay`       | MonoBehaviours and NetworkBehaviours: `Player`, `Enemy`, `Comet`, `PlanetBody`, map and world views | Core, Netcode, VContainer              |
| `PlanetIO.Application`    | Match orchestration, spawners, pools, progression, profile, persistence                         | Core, Gameplay                         |
| `PlanetIO.Infrastructure` | NGO and UGS networking, input, ads, analytics, audio, Play Games, addressables                  | Core, Gameplay                         |
| `PlanetIO.UI`             | UI Toolkit views and presenters, HUD, minimap, camera                                           | Core, Application, Gameplay            |
| `PlanetIO.Bootstrap`      | Lifetime scopes, startup pipeline, composition                                                  | everything                             |

Rules that hold the layers in place:

- Core never mentions Netcode, VContainer, scenes or Unity Services. `RuntimeSourceRulesTests` fails the build of the
  test run if it does.
- Runtime code makes no scene-wide object lookups (`FindObjectsByType`, `FindAnyObjectByType`, `GameObject.Find`).
  `NetworkObjectDependencyInjector` takes the container from `GameLifetimeScope.Active`, which the Game scope sets in
  `Awake` and clears in `OnDestroy`. Everything else receives what it needs through constructors, injection or pools.
- Gameplay components do not call `IObjectResolver.Resolve`. When a dependency would form a cycle, the owner pushes
  the state instead: `GameFlowService` calls `FoodSpawner.SetSimulationActive` on every state transition.
- Movement speed does not depend on size. `Speed_BigPlanetsAreNeverFasterThanSmallOnes` guards it.
- A balance value that has a Core rule (speeds, eat ratio, mass cap, comet speed and damage) is read from that rule.
  Components and prefabs do not keep a serialized copy of it.

## Asset catalogs

Assets that code needs by role (prefabs, sprites, materials, audio cues, scenes) are reached through ScriptableObject
catalogs, never through serialized fields on scene objects or scattered `Resources` and path strings.

| Catalog             | Assembly      | Asset                                      | Holds                                  |
|---------------------|---------------|--------------------------------------------|----------------------------------------|
| `GameAssetCatalog`  | Bootstrap     | `Settings/Catalogs/GameAssets.asset`         | The single root: links every catalog below |
| `SceneCatalog`      | RD.SceneFlow  | `Settings/SceneFlow/SceneCatalog.asset`    | Scenes                                 |
| `PlanetSkinCatalog` | Core          | `Settings/Skins/PlanetSkins.asset`         | Skin ids and sprites                   |
| `SfxCatalog`        | Infrastructure| `Audio/SfxCatalog.asset`                   | Sound cues per `SfxId`                 |
| `ActorPrefabCatalog`| Application   | `Settings/Catalogs/ActorPrefabs.asset`       | Player, enemy and comet prefabs        |
| `VfxPrefabCatalog`  | Application   | `Settings/Catalogs/VfxPrefabs.asset`         | Eat, death and impact effects          |
| `FoodVisualCatalog` | Application   | `Settings/Catalogs/FoodVisuals.asset`        | Food sprite and material               |

- Only `ApplicationLifetimeScope` holds a serialized reference, and only to `GameAssetCatalog`. It validates the root
  at startup and registers each catalog in the container; the Game scope inherits them through its parent.
- Pools, spawners and presenters receive the catalog they need by injection (`ObjectPool<T>.SelectPrefabs`,
  `FoodSpawner.ConstructVisuals`, `ParticleVfxPlayer.Construct`, the player prefab factory in `GameLifetimeScope`).
- A new role-based asset goes into an existing catalog or a new one linked from `GameAssetCatalog`. Add its empty-slot
  check to `GameAssetCatalogTests`.
- Not covered on purpose: materials and sprites wired inside a prefab (for example the comet tail material), the
  `EnemyConfig` on the enemy prefab, UI Toolkit assets and Addressables music addresses
  (`AddressableMusicService`).

## Composition

```
Boot scene
  ApplicationLifetimeScope  (singletons for the whole app)
    SaveStore, PlayerProfileService, ProgressionService, ServiceStateService
    SettingsService (IKeyValueStore -> PlayerPrefs), localization, audio, ads
    NetworkSessionService (entry point)   <- session state machine
    ApplicationBootstrap (entry point)    <- startup pipeline
MainMenu scene
  MenuLifetimeScope  (menu presenters)
Game scene
  GameLifetimeScope  (one per match)
    pools, spawners, FoodSpawner, NetworkWorldReadyState
    MatchWorldInitializer (scoped), GameFlowService, NetworkPlayerSpawner
    WorldDirector, RunResultService, HUD presenters
```

Scoped services die with the Game scene. Application singletons outlive it, so they must not hold references to
match objects. `NetworkSessionService` receives its collaborators through the constructor; it has no
method-injection step.

## Match flow in one paragraph

The menu asks `NetworkSessionService` to start single-player, host, quick play or join. The service runs one numbered
attempt: it starts NGO (and UGS/Relay for online), then the host loads the Game scene through NGO. In the Game scene
`GameFlowService` waits for the host's `MatchWorldInitializer` to finish creating food, comets and bots, then for the
shared `NetworkWorldReadyState`, the local food view and the local player. Only then it enters `Playing`. Details are
in [Lifecycle.md](Lifecycle.md) and [Networking.md](Networking.md).

## Authority model

The host (or the single-player host) is authoritative for food, hazards, damage, spawning and the world day. Clients
render and send input. The cosmic-event schedule, the map and the daily modifier are pure functions of the world day
and the shared orbit clock, so they are computed locally and never sent. The world day itself is a server-written
network variable (`NetworkWorldReadyState.WorldDay`).

## Static state (deliberate)

| Static                         | Why it stays                                                                                  | Reset                                   |
|--------------------------------|-----------------------------------------------------------------------------------------------|-----------------------------------------|
| `OrbitClock`                   | One clock for all gameplay code, offset owned by `GameFlowService`                            | `GameFlowService` start and dispose     |
| `MapFeatureField`              | Hot path read by every `PlanetGravity` each physics step; exposes `GetAnchor(slot)` only      | `WorldDirector.Dispose`                 |
| `GameVfx.Player`               | Gameplay code raises effects without a UI reference; converting it breaks test constructors   | Set and cleared by `ParticleVfxPlayer` |
| `Player.DefeatAnnounced`       | Broadcast of a defeat to the run service on the same peer                                     | Subscribed and unsubscribed in pairs    |
| `ViewBounds`, `FoodViewScale`  | Camera-derived view data read by culling code                                                 | Reset by `PlayerCamera`                 |

See [KnownIssues.md](KnownIssues.md) for the remaining global-state risks.
