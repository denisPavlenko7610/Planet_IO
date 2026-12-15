# Lifecycle

Three state machines drive a session: the app startup pipeline, `NetworkSessionService` (the connection) and
`GameFlowService` (the arena). They are separate on purpose: the first owns data, the second owns sockets and scenes,
the third owns readiness of one match.

## App startup

`ApplicationBootstrap` runs a `StartupPipeline` with dependencies:
`profile` -> `progression` -> `service-state` -> `menu`. Each step has a start and a flush-on-stop. Start is guarded
by a lifetime token; stop flushes saves once and disposes the token. Overlapping start and stop calls are serialized by
an async gate.

## NetworkSessionService

States (`NetworkSessionState`): `Offline`, `StartingHost`, `StartingClient`, `StartingSinglePlayer`, `Connecting`,
`Searching`, `Loading`, `InGame`, `ShuttingDown`, `Failed`.

Rules:

1. A new session can start only from `Offline` or `Failed`, while NGO is not listening and no shutdown is running.
   A second request is rejected without touching the live session or its failure status.
2. Each start creates an **attempt**: an incremented attempt id and a `CancellationTokenSource`, both held by `SessionAttempts` (Core). The NGO handler
   receives the token. Any result that arrives for an attempt that is no longer current leaves its own UGS session and
   is dropped.
3. `State == ShuttingDown` is the only representation of teardown. There are no separate "connecting" or "shutdown
   requested" flags.
4. `TeardownAsync` is the only code that stops NGO and leaves the UGS session. `ReturnToMenuAsync` and
   `AbortStartAsync` both go through it, so one operation owns the `NetworkManager` at a time. A second caller of
   `ReturnToMenuAsync` waits (up to 20 s) for the running teardown; an abort of a stale attempt does nothing.
   Each step (stop NGO, leave the session, reset approval, change scene) catches its own exceptions so a failing step
   never skips the next one. Teardown ends in `Offline` only when NGO stopped and the menu loaded; otherwise it ends in
   `Failed`. The service never stays in `ShuttingDown`.
5. Every wait is bounded and reports `Completed`, `TimedOut` or `Cancelled`: NGO listening 3 s, NGO shutdown 10 s,
   client connection 10 s, re-entrant wait 20 s. UGS SDK calls take no cancellation token: a late result for a stale
   attempt leaves its session (rule 2).
6. `LastFailure` is cleared when a new attempt begins and set only by the code path that fails the session.
7. A local disconnect during a match returns to the menu with a failure (`HostLeft` or `ConnectionFailed`). Outside a
   match it aborts only if an attempt is in flight.
8. `Dispose` is idempotent, invalidates the attempt and unsubscribes from NGO and scene events.

## GameFlowService

States (`GameState`): `None`, `Initializing`, `WaitingForPlayers`, `Playing`, `GameOver`, `ShuttingDown`.

- `StartAsync` moves `Initializing`, starts the orbit clock, and (host only) runs `MatchWorldInitializer`. A
  cancelled or failed initialization returns to the menu through `INetworkSessionService`.
- `WaitingForPlayers` ends when the session is listening, the food view is ready (host: world initialized, guest:
  initial snapshot received), `NetworkWorldReadyState.IsReady` is true and the local player exists.
- All roles share a 15 s readiness deadline. On timeout the message names the first missing piece (food snapshot,
  world, local player) and the player returns to the menu.
- The loading view is hidden once, on entering `Playing`.
- If the session dies while waiting, the state becomes `GameOver` and the loading view is hidden. `Dispose` shuts down
  once.

## Match world

The host runs `MatchWorldInitializer`: it creates food, comets and bots in batches of 20 per frame, then marks the food
replication ready and publishes `NetworkWorldReadyState.MarkReady(worldDay)`. `WorldDirector` builds the map in its
first `Tick` after `IsReady` (so every peer uses the host's day), and stops doing anything after `Dispose`.

## Pools and spawning

Pools only create objects. `Spawner.SpawnObject` takes an inactive object, sets its state, activates it, then spawns
the network object. Nothing sees a half-initialized actor. Pool and VFX components destroy what they created when they
are destroyed.

## Player input

`InputPlayerSystem` creates and enables its controls only for the owning peer, releases them on despawn, destroy and
disable, and re-enables them when the component is enabled again while still spawned and owned.
