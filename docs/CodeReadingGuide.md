# Code reading guide

A suggested order for a new reader. Each step names the files to open and what to look for.

1. **Design in one page.** [GDD.md](GDD.md) sections 1, 4 and 6. Skip appendices.
2. **Layers and composition.** [Architecture.md](Architecture.md), then `Runtime/Bootstrap/LifetimeScopes/*.cs`.
   The scopes are the table of contents of the runtime.
3. **Startup.** `Bootstrap/ApplicationBootstrap.cs` (pipeline steps) and the three save-backed services:
   `PlayerProfileService`, `ProgressionService`, `ServiceStateService`, all on `PendingSave<T>`.
4. **Starting a match.** `Infrastructure/Networking/NetworkSessionService.cs`: read `TryBeginAttempt` (backed by
   `Core/Networking/SessionAttempts`), `StartOnlineSessionAsync`, `ReturnToMenuAsync` and `HandleLocalDisconnect`. Then `RoomAdmission` (host-side
   approval), `SceneLoadProgress`, `NgoSessionNetworkHandler` and `UgsSessionConnector`. [Lifecycle.md](Lifecycle.md) explains the rules.
5. **Inside the Game scene.** `Application/Match/GameFlowService.cs`, `MatchWorldInitializer`,
   `NetworkWorldReadyState`, `NetworkPlayerSpawner`.
6. **The actor.** `Gameplay/Player/Actor/Player.cs`, then its partials by aspect (`Combat`, `Boost`, `Perks`,
   `Lifecycle`, `Respawn`). `PlanetBody` is the shared base of players and bots.
7. **Rules.** `Runtime/Core`: start with `Planets` (size), `Movement`, `Food` (`FoodWorld`, `FoodWire`), `Bots`,
   `World`. These are plain C# and have EditMode tests next to them in `Tests/EditMode/Gameplay`.
8. **Food networking.** `Application/Spawning/Food/FoodReplication.cs` and `Core/Food/State/FoodWire.cs`;
   [Networking.md](Networking.md) lists the guarantees.
9. **The world.** `Application/Match/World/WorldDirector.cs` (rules), `Gameplay/World/WorldFeatureView.cs` (visuals),
   `Core/World` (`CosmicEventRules`, `MapFeatureRules`, `WorldSeedRules`).
10. **Defeat and rewards.** `Application/Progression/RunResultService.cs`, `RunCompletionService`,
    `RunStatsTracker`, `Core/Progression/RunRevivalGate.cs`, `Core/Progression/ProgressionState.cs`.
11. **UI.** `Runtime/UI/HUD/Session/*Presenter.cs` and the UXML under `Assets/_Project/UI`. Presenters take interfaces
    and a view, and subscribe in `Start` and unsubscribe in `Dispose`.
12. **Tests.** [Testing.md](Testing.md). `GameFlowServiceTests` and `FoodNetworkTests` show how the pieces are
    wired without a scene.

## Landmarks worth knowing

- `Spawner.SpawnObject`: inactive object from the pool, state set, activated, then network-spawned.
- `NetworkSessionService.IsCurrent(attempt)`: the guard that stops stale results.
- `OrbitClock.Now`: the shared time that events, moons and comets are computed from.
- `MapFeatureField`: the read-only world data used by gravity every physics step.
