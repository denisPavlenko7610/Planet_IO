# Testing

## Suites

| Suite    | Assembly                  | Runs                  | Content                                                                    |
|----------|---------------------------|-----------------------|----------------------------------------------------------------------------|
| EditMode | `PlanetIO.EditModeTests`  | seconds               | Rules, services with fakes, protocol and wire formats, architecture rules   |
| PlayMode | `PlanetIO.PlayModeTests`  | about 3 minutes       | Single-player match scenarios (`GameFlow`) and loopback NGO (`Networking`)  |

Last full run (December 15, 2026): EditMode 718 of 718 passed. PlayMode 105 of 106 passed; the remaining
`UnityInstantiatedPlayer_IsInjectedBeforeEnable` passes on its own after the stuck-prefab fix below. Open failures are listed in [KnownIssues.md](KnownIssues.md). Tests marked `Explicit` (growth probes) are skipped unless named.

## Running

A PlayMode run that is aborted while VContainer instantiates a prefab can leave that prefab asset inactive in editor
memory without marking it dirty. Every spawned copy then stays disabled and the player does not appear. Reimport the
prefab (for example `Assets/_Project/Prefabs/Actors/Player.prefab`) to reload it from disk.

The editor is shared between sessions. Check the state first, then start a run through the Unity CLI:

```powershell
unity command test status --project-path "C:\_DiskE\Projects\Unity\Planet_IO" --format json
unity command test run --mode editor --async-tests --caller plugin --skill unity-cli --project-path "C:\_DiskE\Projects\Unity\Planet_IO" --format json
unity command test status --detail failures --project-path "C:\_DiskE\Projects\Unity\Planet_IO" --format json
```

Use `--mode playmode` for PlayMode, and `--filter <name> --filter-type TestName` for one fixture. Recompile with
`unity command script recompile` and read errors with `unity command console get --level error --tail 40`.
A stale build can report old results: confirm that the run's duration and test count changed.

## Where to add a test

- A new rule in `Core`: EditMode next to the existing rule tests under `Tests/EditMode/Gameplay`.
- A service with a fake dependency: `Tests/EditMode/Match`, `Profile`, `Progression` or `Services`. Shared doubles are
  in `Tests/EditMode/Support` (`ServiceTestDoubles`: `FakeNetworkSession`, `FakePlayerRegistry`, and others).
  `Awaitable.NextFrameAsync` never completes in EditMode; use `AwaitableExtensions.Completed` in fakes.
- A scene or physics behavior: PlayMode `GameFlow` (`StartMoonGame`, `StartSoloGame` helpers).
- A wire format or replication rule: `FoodWorldTests` (EditMode) and `FoodNetworkTests` (loopback NGO).
- A structural rule about source files: `RuntimeSourceRulesTests`.

## Reflection in tests

Several PlayMode tests call private members by name (`UpdatePhase`, `UpdateAnchor`, `UpdateWormholes`,
`DamageInsideBlackHole`, `LaunchMeteors`, `ServerFinish`, `UpdateVisuals` on `WorldDirector`; `_readinessDeadline` on
`GameFlowService`; `OnSceneEvent`, `OnClientConnected` on `NetworkSessionService`). Renaming those members fails the
tests with a clear "not found" message. Keep the names or update the tests in the same change.

## Not covered

- Real devices (Android) and browsers (WebGL).
- Real UGS and Relay (the suites use loopback transport and fakes).
- Balance and growth pace: use the explicit growth probes and a playtest.
