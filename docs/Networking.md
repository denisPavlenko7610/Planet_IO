# Networking

## Stack

- NGO (`NetworkManager`) with Unity Transport. Online play uses UGS Multiplayer Sessions and Relay
  (`UgsSessionConnector`); single-player is a local host.
- `NetworkSessionService` owns the connection state machine ([Lifecycle.md](Lifecycle.md)).
- `NgoSessionNetworkHandler` starts and stops NGO for one attempt. It throws on cancellation before start and on each
  client wait frame, treats `StopAsync` of a cancelled attempt as a no-op, and bounds shutdown to 10 s.
- `UgsSessionConnector` creates, joins or quick-plays a session and returns it. The service then adopts it
  (`Adopt`) only if the attempt is still current, otherwise leaves it (`LeaveAsync(session, closeRoom)`).
- `ConnectionApprovalHandler` validates the connection payload: protocol version and room capacity.
- `RoomAdmission` (host only) adds the session checks. A request that arrives before the UGS session is adopted is
  left pending (`response.Pending`) and resolved right after `Adopt`, so the membership check is never skipped. The
  room limit counts clients that were approved but have not finished connecting (15 s grace), and a `PlayerId` that
  is connected or still connecting cannot be approved twice.
- Single-player uses Unity Transport on loopback, except in WebGL players, where it switches to NGO's
  `SinglePlayerTransport` because browsers cannot listen on sockets.

## Trust model

The `PlayerId` in the payload is self-reported. The host only checks that it belongs to a member of the UGS session,
is not the host's own id and is not already in use. A session member could still claim another member's id. This
is seat bookkeeping, not authentication, and there is no anti-cheat: the host is authoritative for gameplay but
trusts the owner's input and its `ContinueRpc`.

## Protocol version

`RoomRules.ProtocolVersion` is `planet-io/9`. Bump it when anything changes that old peers cannot understand (scene
flow, message layout, how the world is derived). Version 9: the world day is host-owned.
Mismatches fail with `SessionFailure.VersionMismatch`.

## Failure codes

`SessionFailure`: `ConnectionFailed`, `HostLeft`, `RoomFull`, `VersionMismatch`, `MatchLoadFailed`. The menu shows the
localized text for the stored `LastFailure`.

## Host leaves

Online matches end for everybody when the host leaves. Guests see `HostLeft` and return to the menu.

## What the server owns

Food, damage and hazards, spawning, loot, the world day, defeat and respawn. Clients send input and requests. A
`ContinueRpc` after a rewarded ad is trusted locally (see [KnownIssues.md](KnownIssues.md)).

## Food replication

Food is not a set of NetworkObjects. `FoodReplication` sends it with NGO named messages (`PlanetIO.Food.v1`):

| Message   | Direction        | Content                                                                    |
|-----------|------------------|----------------------------------------------------------------------------|
| `Request` | client -> server | ask for a snapshot; retried every 2 s until one is complete                |
| `Begin`, `Chunk`, `End` | server -> client | snapshot with a token, chunks of records and an FNV-1a checksum    |
| `Delta`   | server -> clients| changed records, flushed every 0.1 s                                       |
| `Effects` | server -> clients| eat effects (position, size, flavor, golden)                               |

Safety properties, all covered by `FoodWorldTests` and `FoodNetworkTests`:

- A record id is `0x8000... | generation << 32 | slot`. A stale id never matches a reused slot (`Find` compares the
  whole id).
- Every packet carries an epoch and a revision. A new epoch rejects old packets, a revision gap requests a repair
  snapshot, a bad checksum discards the snapshot.
- The server ignores requests before the world is ready, from itself, from unknown clients and any packet whose size
  is not exactly the request size. Snapshots to one client are rate-limited to one per second.
- Clients only receive deltas after they have received a snapshot.

## Shared world day

The schedule of cosmic events, the map features and the daily modifier come from one integer, the UTC day number.
The host computes it once (`WorldSeedRules.DayNumber(DateTime.UtcNow)`) and writes it to the
`NetworkWorldReadyState.WorldDay` network variable before it sets the ready flag, so every peer reads a day that
matches the flag. Guests never use their own clock for gameplay.
