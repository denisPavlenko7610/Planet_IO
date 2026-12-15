# Persistence

## Stores

| What                          | Where                                              | Access                                   |
|-------------------------------|----------------------------------------------------|------------------------------------------|
| Profile (name, skin, best score, leaderboard bookkeeping) | `SaveStore` slot `player-profile`  | `PlayerProfileService`         |
| Progression (xp, dust, missions, streak, run ledger)      | `SaveStore` slot `player-progress` | `ProgressionService`           |
| Platform service state (Play Games, review, cloud queue)  | `SaveStore` slot `service-state`   | `ServiceStateService`          |
| Settings and room preferences | `PlayerPrefs` through `IKeyValueStore`, key prefix `PlanetIO.Settings.` | `SettingsService`, `SettingsRoomPreferences` |
| Tutorial progress             | `PlayerPrefs`, prefix `PlanetIO.Onboarding.`        | `TutorialService`                        |

`SaveStore` comes from the shared `RD.Save` module. It writes files under `persistentDataPath/Saves`.

## Write path

`PendingSave<T>` is the single write lifecycle. `MarkDirty` sets a flag and starts a write immediately. While a write
runs, further changes only set the flag again and the loop writes the newest state afterwards. `FlushAsync` waits for
the in-flight write and rethrows its failure. A failed write keeps the flag set so the next change or flush retries.
Writes of one slot never overlap (an async gate). The state is serialized synchronously on the main thread at the
start of each write, so no separate snapshot is needed: a change made during a write sets the flag and is written
next. A suspended `PendingSave` (see below) never writes.

Flush points: app stop (startup pipeline), `OnApplicationPause(true)` for profile, progression, service state and the
cloud queue. Writes start immediately and the pause hook flushes pending changes.

## Reward accounting

Each run has a `RunId`. `ProgressionState.ApplyRun` compares it with `LedgerRunId`: the same run pays only the
difference, a new run pays in full. That is why Continue (same run) and a repeated defeat cannot double-credit.
`RunResultService` completes a run once per defeat result and blocks Double Dust after it is claimed or while Play Again
is pending. Rewarded-ad callbacks are ignored when the result they were requested for is no longer current or the
service is disposed. `RunRevivalGate.FinishDoubleDust` and `FinishContinue` return true only for the first matching
callback of an open request, so a repeated callback pays nothing. Once Continue is granted it counts as used
(`ContinueUsed`) even if the server never revives; after 10 s without an answer from the server the pending Continue or
Play Again is released so the defeat screen works again. The server keeps its own once-per-life check
(`_continueUsedThisLife`).

`_personalRecordPeak` (best-score submission) and `RunStatsTracker` peak capacity (run summary for XP) currently hold
the same value; they are kept apart because one feeds the leaderboard and the other the reward ledger.

## Cloud sync

`CloudSyncService` marks a sync as successful only in the completion callback with a successful result: `IsSynced`
and the upload rate limit start then, never in the merge step. A failed write keeps the upload pending. Each sync has
an attempt number; a reply for an older attempt, or after `Dispose`, changes nothing. A sync that gets no reply in
90 s is abandoned and the next request starts a new one. The cloud copy never replaces a local save: it is merged in
memory and written through the normal local save path.

## Browser (WebGL)

`OnApplicationPause` and `OnApplicationQuit` are not reliable in a browser tab. Writes start immediately on every
change, which is the only dependable path there.

## Loading and corruption

`SaveStore.LoadAsync` validates the payload. If the primary copy is missing or invalid and the storage supports
backups, it reads the backup copy. The file store supports these backups.

What each service does when the load still fails:

| Service              | Missing slot | Corrupt slot (no valid copy) | Newer version | Read error (I/O) |
|----------------------|--------------|------------------------------|---------------|------------------|
| `PlayerProfileService` | Imports the legacy `PlayerPrefs` profile once and writes the slot | Startup fails and the payload is kept (`CorruptedSave_FailsStartupAndKeepsPayload`) | Startup fails | Startup fails |
| `ProgressionService` and `ServiceStateService` | Defaults | Logs, uses defaults; the slot is rewritten (the file store keeps the broken copy as `.bak` for one write) | Logs, uses defaults, writes suspended for the session | Retried once; then logs, uses defaults, writes suspended for the session |

`SaveSlotLoader` does this classification. A suspended slot keeps the stored data untouched, and `CloudSyncService`
does not sync while progression writes are suspended, so defaults are never uploaded over the cloud copy. The next
launch reads the slot again.

The profile behavior is deliberate (the nickname, skins and best score are not silently replaced), but it leaves the
player without a menu. See [KnownIssues.md](KnownIssues.md).

The `IOException: disk full` line in the editor console during EditMode runs comes from a test that simulates a
failing storage (`FailedWrite_DoesNotBlockLaterSaves`). It is expected output.

## Changing a format

Add fields with defaults and keep old ones readable. Do not change slot names or `PlayerPrefs` prefixes; they are the
user's data.
