# Known issues and remaining work

## Open risks

| # | Area | Issue | Impact | Suggested next step |
|---|------|-------|--------|---------------------|
| 1 | Persistence | A corrupt `player-profile` slot fails startup on purpose (`CorruptedSave_FailsStartupAndKeepsPayload`). The player stays on the boot scene with no menu | Rare, but unrecoverable without clearing app data | Product decision: show a recovery prompt (retry or reset, keeping the broken payload aside) |
| 2 | Network trust | `ContinueRpc` after a rewarded ad is not verified by the server. In multiplayer a modified client can revive once per life without the ad | Low (no currency involved) | Server-side cooldown or token, only if multiplayer revenue matters |
| 3 | Statics | `OrbitClock`, `MapFeatureField`, `GameVfx.Player`, `Player.DefeatAnnounced`, `ViewBounds`, `FoodViewScale` are global | Balanced today; a second concurrent match in one process would break | Move behind scoped services when a feature needs two matches |
| 4 | Platforms | No Android device run has been done | Unknown device behavior | Run the checklist in [Platforms.md](Platforms.md) |
| 6 | Android vitals | Play Console flags "deprecated APIs for edge-to-edge" and "edge-to-edge may not display for all users". The only deprecated call is in Unity's `DisplayCutoutSupport` (`SHORT_EDGES` cutout mode), which our code cannot remove | Recommendation only, not a release blocker | Check HUD and menus on an Android 15+ device with a camera cutout in both landscape rotations; recheck the warning after each Unity upgrade |
| 7 | Performance | The render resolution cap and the standard tier's HDR and bloom are not measured on a device | Heat and frame time on 1440p phones are unknown | Profile on a 1440p phone (frame time, temperature, PSS) with and without HDR; tune `RenderResolutionRules` caps |
| 8 | Food types | Loot is still recognized by `ValueMultiplier == LootValue` in `FoodSpawner.Respawn`. Nothing changes a dropped record's multiplier today, so the counts stay right | A future change to dropped multipliers would miscount the loot and boost-drop caps | Add an explicit kind to `FoodRecord` (not sent on the wire) with the next food change |
| 9 | Input | A boost key held through death, respawn or a pause does not boost again until it is pressed again, because `IBoostInput` only reports changes | Minor; the server and the client agree (both stop) | Add a held state to `IBoostInput` when `InputPlayerSystem` is next changed |
| 10 | Platforms | The WebGL `SinglePlayerTransport` switch was restored on December 15, 2026 after it had been dropped from `NetworkSessionService` | A WebGL build from December 11 to 15 cannot start single-player | Rebuild WebGL and run the browser check in [Platforms.md](Platforms.md) |

## Large classes not split yet

These remain larger than the goal and have a concrete plan:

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
