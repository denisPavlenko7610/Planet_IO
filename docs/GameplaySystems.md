# Gameplay systems

Numbers and design intent live in [GDD.md](GDD.md). This page maps each system to the code that implements it.

| System                  | Rules (pure, tested)                                   | Runtime                                                           |
|-------------------------|--------------------------------------------------------|-------------------------------------------------------------------|
| Size and score          | `Core/Planets` (`PlanetSizeRules`, `Constants`)         | `Player`, `PlanetBody`                                            |
| Movement and boost      | `Core/Movement`                                         | `PlayerMovement`, `Player.Boost`                                  |
| Camera and zoom         | `Core/Presentation`                                     | `PlayerCamera`, `ViewBounds`, `FoodViewScale`                     |
| Food                    | `Core/Food` (`FoodWorld`, `FoodRecord`, `FoodWire`, `PendingPiles`) | `FoodSpawner`, `LootDrop`, `FoodReplication`, `FoodViewRenderer` |
| Magnet                  | `Core/Food` field map and sweep rules                   | `FoodSpawner`                                                     |
| Moons and raids         | `Core/Moons` (`MoonRules`, `MoonRing`, `MoonGeometry`)  | `PlanetBody.Moons`, `PlanetBody.ContactSweep`, `EnemyMovement.MoonRaids` |
| Combat and loot         | `Core/Combat` (`CombatRules`)                           | `Player.Combat`, `ILootSpawnService`                              |
| Gravity                 | `Core/Planets` gravity rules                            | `PlanetGravity`, `MapFeatureField`                                |
| Tiers and perks         | `Core/Perks`, tier rules                                | `Player.Perks`                                                    |
| Bots                    | `Core/Bots` (`EnemyDecisionRules`)                      | `Enemy`, `EnemyAwareness`, `EnemyMovement`, `EnemyBoost`, `EnemyDash` |
| Comets                  | comet rules in Core                                     | `Comet`, `CometMovement`, `CometSpawner`                          |
| Cosmic events and map   | `CosmicEventRules`, `MapFeatureRules`, `WorldSeedRules`, `DailyModifierRules` | `WorldDirector` (rules), `WorldFeatureView` (visuals) |
| Progression and missions| `Core/Progression` (`ProgressionState`)                 | `ProgressionService`, `RunResultService`, `RunCompletionService`  |

## World events in detail

`WorldDirector.Tick` runs on every peer:

1. Waits for `NetworkWorldReadyState.IsReady`, then builds the map from `WorldDay` once.
2. While gameplay is active, finds the current event from the seed and orbit clock and moves through
   `WorldEventPhase.Idle -> Warning -> Active -> Idle`, raising `Warned`, `Started`, `Ended`.
3. Updates the black hole anchor (gravity and food deflection) and tells `WorldFeatureView` what to draw.
4. On the server only, every 0.1 s: black hole damage (once per planet per event), wormhole teleports with a
   per-planet cooldown (expired entries are pruned), and loot at the end of each event.
5. Meteor showers launch up to 12 active, spawned comets taken from `ObjectPool<Comet>.Created` and return them to
   random flight afterwards.

Visual objects belong to `WorldFeatureView` and `BlackHoleVisual`; disposing the director disposes them and resets
`MapFeatureField`.

## Rules that must not change silently

- Speed never grows with size (`Speed_BigPlanetsAreNeverFasterThanSmallOnes`).
- Eating needs a mass ratio of at least 1.08; contact rules are in `RulesAuditTests`.
- Food ids carry a generation, so replicas and sweeps cannot touch a reused slot.
- After a change to size, speed, zoom or the magnet, re-measure the growth pace (GDD section 4) in a playtest. The
  explicit PlayMode growth probes exist for this and are skipped in normal runs.
