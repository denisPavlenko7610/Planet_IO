# Known issues and remaining work

Status as of December 8, 2026, after the stabilization pass ([RefactoringReport.md](RefactoringReport.md)).

## Open risks

| # | Area | Issue | Impact | Suggested next step |
|---|------|-------|--------|---------------------|
| 1 | Persistence | A corrupt `player-profile` slot fails startup on purpose (`CorruptedSave_FailsStartupAndKeepsPayload`). The player stays on the boot scene with no menu | Rare, but unrecoverable without clearing app data | Product decision: show a recovery prompt (retry or reset, keeping the broken payload aside) |
| 2 | Web | `BrowserSaveStorage` has no backup copy, so a corrupt slot cannot fall back | Rare data loss on Web | Add a backup key written before each save |
| 3 | Network trust | `ContinueRpc` after a rewarded ad is not verified by the server. In multiplayer a modified client can revive once per life without the ad | Low (no currency involved) | Server-side cooldown or token, only if multiplayer revenue matters |
| 4 | DI | `NetworkObjectDependencyInjector` finds the scope with `FindAnyObjectByType<GameLifetimeScope>()` | Works, runs only at object creation; hides a dependency | Register a scope reference in a small static holder owned by `GameLifetimeScope` |
| 5 | Statics | `OrbitClock`, `MapFeatureField`, `GameVfx.Player`, `Player.DefeatAnnounced`, `ViewBounds`, `FoodViewScale` are global | Balanced today; a second concurrent match in one process would break | Move behind scoped services when a feature needs two matches |
| 6 | Platforms | No Android device run and no WebGL build or browser run were done in the pass | Unknown device and browser behavior | Run the checklist in [Platforms.md](Platforms.md) |
| 7 | Process | The task asked for XML docs on public APIs; the project rule is no code comments. Docs live in `docs/` | Style conflict | Keep the project rule |

## Large classes not split yet

The pass fixed behavior first. These remain larger than the goal and have a concrete plan:

| Class | Lines | Plan |
|-------|-------|------|
| `NetworkSessionService` | 721 | Room admission (`RoomAdmission`), loading progress (`SceneLoadProgress`) and attempt bookkeeping (`SessionAttempts`, Core) are already extracted. What is left is the state machine itself (start, abort, teardown and return to menu), which is one sequence and is kept in one place on purpose. The tests reach `OnSceneEvent` and `OnClientConnected` by reflection, so keep those |
| `EnemyMovement` | 496 (+110 `MoonRaids`) | Boost and dash are already extracted (`EnemyBoost`, `EnemyDash`). Next: move raid and wander decisions fully into `EnemyDecisionRules` in Core; leave steering in the component. Tests reach `Think`, `UpdateBoost`, `ApplyDifficulty`, `_desiredDirection` and `_targetPlanet` by reflection |
| `PlanetBody.Moons` | 473 | Ring geometry is already in Core (`MoonRing`, `MoonGeometry`); the strike resolution stays (see the `PlanetBody` row below). Tests reach `_moons`, `_clashCooldown`, `_clashStepTimer`, `_moonStepTimer` and `ResolveMoonClashes` by reflection, and the network variables and the impact RPC must stay on the `NetworkBehaviour` |
| `FoodSpawner` | 292 | Pending piles (`PendingPiles`, Core) and `LootDrop` are already extracted. Next, only if it grows: comet-trail food. Tests reach `Update` and `_replication` by reflection |
| `RunResultService` | 319 | Statistics tracking (`RunStatsTracker`) and the Continue, Play Again and Double Dust state (`RunRevivalGate`, Core) are already extracted. What is left is the wiring to the local player and the ad callbacks, which needs the `Player`, the ads service and the progression service |
| `Player.*` partials | 234 + 306 + 170 + ... | Already split by aspect. The perk offer state (`_pendingOffers`, `_offerCount`, `_offerRemaining`) could become a plain `PerkOfferQueue` in Core, but about ten test lines set those fields by reflection, so do it together with the next perk change |
| `PlanetBody` strike and capture | in `PlanetBody.Moons` (473) | Left as is on purpose: `NetworkVariable` declarations must keep their order, the impact RPC and damage attribution live on the `NetworkBehaviour`, and tests set its timers directly. A split would add risk without removing coupling |

Namespaces were not bulk-renamed: the churn is large and the risk to serialized type names is real. Folder names
already follow the layers.

## Things that looked wrong and were checked

- Transport restoration after a session, `PendingSave` write ordering and `MinimapView` re-initialization are correct.
- Food ids cannot hit a reused slot (generation in the id), and corrupt or out-of-order packets are rejected.
- Rewards cannot be credited twice for one run (`LedgerRunId`).
- The static VFX and defeat-event holders are subscribed and cleared in pairs.
