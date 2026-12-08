# Known issues and remaining work

Status as of December 8, 2026, after the stabilization pass ([RefactoringReport.md](RefactoringReport.md)).

## Open risks

| # | Area | Issue | Impact | Suggested next step |
|---|------|-------|--------|---------------------|
| 1 | Persistence | A corrupt `player-profile` slot fails startup on purpose (`CorruptedSave_FailsStartupAndKeepsPayload`). The player stays on the boot scene with no menu | Rare, but unrecoverable without clearing app data | Product decision: show a recovery prompt (retry or reset, keeping the broken payload aside) |
| 2 | Web | `BrowserSaveStorage` has no backup copy, so a corrupt slot cannot fall back | Rare data loss on Web | Add a backup key written before each save |
| 3 | Network trust | `ContinueRpc` after a rewarded ad is not verified by the server. In multiplayer a modified client can revive once per life without the ad | Low (no currency involved) | Server-side cooldown or token, only if multiplayer revenue matters |
| 4 | DI | `NetworkObjectDependencyInjector` finds the scope with `FindAnyObjectByType<GameLifetimeScope>()` | Works, runs only at object creation; hides a dependency | Register a scope reference in a small static holder owned by `GameLifetimeScope` |
| 5 | Async | `AdMobRewardedService.ReloadAfterDelayAsync` and `MobileRuntimeService.ReleaseUnusedResourcesAsync` do not catch generic exceptions | An exception would be unobserved | Wrap both in try/catch with `UnityLogger.LogException` |
| 6 | Statics | `OrbitClock`, `MapFeatureField`, `GameVfx.Player`, `Player.DefeatAnnounced`, `ViewBounds`, `FoodViewScale` are global | Balanced today; a second concurrent match in one process would break | Move behind scoped services when a feature needs two matches |
| 7 | Platforms | No Android device run and no WebGL build or browser run were done in the pass | Unknown device and browser behavior | Run the checklist in [Platforms.md](Platforms.md) |
| 8 | Repository | The git index in the working copy is corrupt (all zero bytes). Git commands that read the index fail | Blocks `git status`, commit | `git read-tree HEAD` rebuilds it; left for the owner to run |
| 9 | Process | The task asked for XML docs on public APIs; the project rule is no code comments. Docs live in `docs/` | Style conflict | Keep the project rule |

## Large classes not split yet

The pass fixed behavior first. These remain larger than the goal and have a concrete plan:

| Class | Lines | Plan |
|-------|-------|------|
| `NetworkSessionService` | 795 | Extract the attempt bookkeeping (`TryBeginAttempt`, `InvalidateAttempt`, `IsCurrent`) and the teardown into one `SessionAttempt` helper; keep the public interface. The tests reach `OnSceneEvent` and `OnClientConnected` by reflection, so keep those |
| `EnemyMovement` | 591 | Move raid and wander decisions fully into `EnemyDecisionRules` in Core; leave steering in the component |
| `PlanetBody.Moons` | 539 | Extract moon slot bookkeeping and damage into a plain `PlanetMoons` class owned by `PlanetBody` |
| `FoodSpawner` | 390 | Separate comet-trail and loot spawning from the table owner |
| `RunResultService` | 385 | Split run statistics tracking from ad-driven revive and double-dust handling |
| `Player.*` partials | 234 + 306 + 170 + ... | Already split by aspect; move perk selection state to a plain class when perks change next |

Namespaces were not bulk-renamed: the churn is large and the risk to serialized type names is real. Folder names
already follow the layers.

## Things that looked wrong and were checked

- Transport restoration after a session, `PendingSave` write ordering and `MinimapView` re-initialization are correct.
- Food ids cannot hit a reused slot (generation in the id), and corrupt or out-of-order packets are rejected.
- Rewards cannot be credited twice for one run (`LedgerRunId`).
- The static VFX and defeat-event holders are subscribed and cleared in pairs.
