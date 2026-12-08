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
- Scene-wide object lookups (`FindObjectsByType`, `FindAnyObjectByType`, `GameObject.Find`) exist in one place:
  `NetworkObjectDependencyInjector`, which locates the active `GameLifetimeScope`. Everything else receives what it
  needs through constructors or pools.
- Movement speed does not depend on size. `Speed_BigPlanetsAreNeverFasterThanSmallOnes` guards it.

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
