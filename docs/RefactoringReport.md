# Refactoring report: stabilization pass

Date: December 8, 2026. Scope: behavior-preserving cleanup and stabilization of the network lifecycle, match flow,
pools, input and world systems. No new mechanics, no balance changes.

## Verification

| Check                         | Result                                                                                         |
|-------------------------------|------------------------------------------------------------------------------------------------|
| Editor compile                | Passed, no errors (script recompile via the Unity CLI)                                         |
| EditMode                      | 645 of 645 passed (620 existing, 25 new: world day, architecture, moon geometry, pending piles, session attempts, revival gate) |
| PlayMode (full)               | 105 of 105 passed, 182 s (re-run after the fifth round)                                        |
| Android build and device run  | Not done                                                                                       |
| WebGL build and browser run   | Not done                                                                                       |
| Real UGS and Relay session    | Not done (loopback NGO and fakes only)                                                         |
| Growth pace playtest          | Not done; no size, speed, zoom or magnet rules were changed                                    |

Both suites were run in full on the final code, after the fifth round of extractions.

## Bugs fixed

| # | Area | Problem | Fix |
|---|------|---------|-----|
| 1 | World | Each device derived the map seed, daily modifier and event schedule from its own UTC clock, so peers could see different maps near midnight or with a wrong clock | The host publishes the world day (`NetworkWorldReadyState.WorldDay`); `WorldDirector` builds from it. Protocol is now `planet-io/9` |
| 2 | Session | A connect result that arrived after the player cancelled or restarted was adopted | Per-attempt id and cancellation token; a stale result leaves its own session |
| 3 | Session | Teardown waited without bounds and could stay in `ShuttingDown`; a second return-to-menu raced the first | Timeouts on every wait, re-entrant callers wait for the first teardown, teardown always ends `Offline` or `Failed` |
| 4 | Session | `_connectingOnline` and `_shutdownRequested` flags duplicated the state machine | Removed; `State == ShuttingDown` plus a disposed flag |
| 5 | Session | `LastFailure` was cleared by every state change, losing the message the menu was about to show | Cleared only when a new attempt begins, set only on failure |
| 6 | DI | `ConfigureSettings` and `ConfigureSession` method injection left services half-built until injected | Constructor injection for `NetworkSessionService`, `GameFlowService`, `SettingsPresenter` |
| 7 | Match | Only guests had a readiness deadline, so a host could wait forever; readiness ignored the local player; the loading view was hidden every tick; a late init result forced an invalid transition | One 15 s deadline for all roles, local player required, hide once, state check after init |
| 8 | Spawning | A failed player spawn left an orphan object; a fully blocked spawn area was silent | Orphan destroyed with a warning; least-crowded candidate chosen and a warning logged |
| 9 | Pools | Pooled objects were activated before their state was set | Pools only create; `Spawner` sets state, then activates, then spawns. Pools clean up on destroy |
| 10 | Input | Controls could be created twice or left subscribed across respawn and enable/disable | Paired `EnableInput` and `ReleaseInput`, owner-only |
| 11 | VFX | Camera looked up on every effect, effects and pools survived the player | Cached camera, cleanup in `OnDestroy` |
| 12 | UI | `SettingsView.CreateFill` added a duplicate child on re-init | Reuses the existing fill |
| 13 | World | Wormhole cooldown table grew without bound | Expired entries pruned |
| 14 | World | Events and tutorial scanned the whole scene for comets (`FindObjectsByType`) | Injected `ObjectPool<Comet>.Created`; an architecture test forbids new scene-wide lookups |
| 15 | Async | `AdMobRewardedService.ReloadAfterDelayAsync` and `MobileRuntimeService.ReleaseUnusedResourcesAsync` could leave an exception unobserved | Both catch and log |
| 16 | Build | The baseline did not compile after the UnityTemplates upgrade (`ISettingsStore` removed) | Moved to `IKeyValueStore` and `PlayerPrefsKeyValueStore` with the same key format |

## Structure changes

- `WorldDirector` is one non-partial class for rules and server effects. Visuals moved into `WorldFeatureView` and
  `BlackHoleVisual` (`Gameplay/World`). The director no longer depends on a visual root.
- `WorldEventPhase` is a Core enum instead of a private nested one.
- `MatchWorldInitializer` is a public sealed scoped service with validated arguments.
- `MapFeatureField.Anchors` (public mutable array) became `GetAnchor(slot)`.
- `SceneContainers` and `GameVfx` moved from `Core` to `Gameplay`, with their `.meta` files; namespaces and GUIDs are
  unchanged. Core no longer contains Unity scene or object code, and a test enforces it.
- `ObjectPool<T>` exposes `Created` and `GetInactive()`.
- The unused `using VContainer;` in `SettingsPresenter` was removed.

## Size

The correctness work added code. Production line counts for the main files, before and after:

| File | Before | After |
|------|--------|-------|
| `NetworkSessionService` (+ `RoomAdmission` 70, `SceneLoadProgress` 80, `SessionAttempts` 48 in Core) | 675 | 721 (+198) |
| `RunResultService` (+ `RunStatsTracker` 102, `RunRevivalGate` 85 and `RevivalRequest` 9 in Core) | 385 | 319 (+196) |
| `EnemyMovement` (+ `EnemyBoost` 110, `EnemyDash` 80) | 591 | 496 (+190) |
| `PlanetBody.Moons` (+ `MoonRing` 61, `MoonGeometry` 80 in Core) | 539 | 473 (+141) |
| `FoodSpawner` (+ `LootDrop` 65, `PendingPile` 18, `PendingPiles` 34 in Core) | 390 | 292 (+117) |
| `GameFlowService` | 229 | 240 |
| `NetworkPlayerSpawner` | 106 | 147 |
| `InputPlayerSystem` | 68 | 90 |
| `WorldDirector` (+ visuals) | 399 (+289 in two partials) | 447 (+289 in two classes) |

Across 36 changed C# files the diff is +954 and -499 lines including tests. The goal of smaller classes was not
fully reached for `NetworkSessionService`: a second round moved host-side admission into `RoomAdmission`, loading
progress into `SceneLoadProgress` and run statistics into `RunStatsTracker` without changing behavior, and the plan for
the rest is in [KnownIssues.md](KnownIssues.md). Production type count grew by sixteen small types (`WorldFeatureView`,
`BlackHoleVisual` replacing a nested class, `WorldEventPhase`, `RoomAdmission`, `SceneLoadProgress`, `RunStatsTracker`,
`EnemyBoost`, `EnemyDash`, `MoonRing`, `MoonGeometry`, `LootDrop`, `PendingPile`, `PendingPiles`, `SessionAttempts`, `RunRevivalGate`, `RevivalRequest`).

## Removed code

`_connectingOnline`, `_shutdownRequested`, `[Inject] ConfigureSettings`, `[Inject] ConfigureSession`,
`ObjectPool.ActivatePooledObject`, the nested `WorldDirector.Phase`, `WorldDirector.Start`, the `IStartable` entry on
`WorldDirector`, `WorldDirector.Visuals.cs`, `WorldDirector.BlackHoleVisual.cs`, per-tick `Hide()`, the two scene-wide
comet lookups.

## Added tests

`WorldSeedRules_DayNumberCountsUtcDaysSinceUnixEpoch`, `RuntimeSources_LookUpSceneObjectsOnlyToFindTheGameScope`,
`CoreSources_DoNotDependOnNetworkingInjectionOrScenes`, six `MoonGeometryTests` (nearest moon in range, broken moons
ignored, clash midpoint, out-of-reach bodies, empty rings, slot bounds), four `PendingPilesTests` (merge by sector,
first-seen order, empty take, fresh pile after a take), five `SessionAttemptsTests` (supersede, invalidate, dispose),
seven `RunRevivalGateTests` (one request at a time, declined and granted continue, double dust once, reset), plus updated `GameFlowServiceTests`, `ConnectionApprovalTests`,
`FoodNetworkTests` and `GameFlowTests.World` for the new constructors and fields, and `FakeNetworkSession` and
`FakePlayerRegistry` doubles.

## Decisions and deviations from the task

- No code comments or XML docs were added (project rule); documentation is in `docs/`.
- Statics were kept where converting them broke more than it fixed ([Architecture.md](Architecture.md)).
- `Player` and the strike resolution in `PlanetBody` were reviewed and left as they are (reasons in
  [KnownIssues.md](KnownIssues.md)). `NetworkSessionService`, `RunResultService`, `EnemyMovement`, `PlanetBody.Moons`
  and `FoodSpawner` were partly decomposed in the later rounds.
- Namespaces were not bulk-changed.
- No commit was made. The git index is corrupt in this working copy; `git read-tree HEAD` repairs it.
- The existing `docs/GDD.md` was updated first for the design-level change (shared world day, protocol 9).

## Recommended reading order

[CodeReadingGuide.md](CodeReadingGuide.md).
