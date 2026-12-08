# Persistence

## Stores

| What                          | Where                                              | Access                                   |
|-------------------------------|----------------------------------------------------|------------------------------------------|
| Profile (name, skin, best score, leaderboard bookkeeping) | `SaveStore` slot `player-profile`  | `PlayerProfileService`         |
| Progression (xp, dust, missions, streak, run ledger)      | `SaveStore` slot `player-progress` | `ProgressionService`           |
| Platform service state (Play Games, review, cloud queue)  | `SaveStore` slot `service-state`   | `ServiceStateService`          |
| Settings and room preferences | `PlayerPrefs` through `IKeyValueStore`, key prefix `PlanetIO.Settings.` | `SettingsService`, `SettingsRoomPreferences` |
| Tutorial progress             | `PlayerPrefs`, prefix `PlanetIO.Onboarding.`        | `TutorialService`                        |

`SaveStore` comes from the shared `RD.Save` module. On Android and desktop it writes files under
`persistentDataPath/Saves`. On WebGL `BrowserSaveStorage` stores payloads in `PlayerPrefs` under `PlanetIO.Save.<slot>`
and calls `PlayerPrefs.Save()` after every write.

## Write path

`PendingSave<T>` is the single write lifecycle. `MarkDirty` sets a flag and starts a write immediately. While a write
runs, further changes only set the flag again and the loop writes the newest state afterwards. `FlushAsync` waits for
the in-flight write and rethrows its failure. A failed write keeps the flag set so the next change or flush retries.

Flush points: app stop (startup pipeline), `OnApplicationPause(true)` for profile, progression, service state and the
cloud queue. Because writes start immediately, the pause hook is a safety net, not the only save path; this matters on
WebGL where tab visibility events are unreliable.

## Reward accounting

Each run has a `RunId`. `ProgressionState.ApplyRun` compares it with `LedgerRunId`: the same run pays only the
difference, a new run pays in full. That is why Continue (same run) and a repeated defeat cannot double-credit.
`RunResultService` completes a run once per defeat result and blocks Double Dust after it is claimed or while Play Again
is pending. Rewarded-ad callbacks are ignored when the result they were requested for is no longer current.

## Loading and corruption

`SaveStore.LoadAsync` validates the payload. If the primary copy is missing or invalid and the storage supports
backups, it reads the backup copy. File storage does (Android, desktop); `BrowserSaveStorage` does not, so a corrupt
slot on Web has no second chance.

What each service does when the load still fails:

| Service              | Missing slot                                    | Corrupt slot                                                     |
|----------------------|-------------------------------------------------|------------------------------------------------------------------|
| `PlayerProfileService` | Imports the legacy `PlayerPrefs` profile once and writes the slot | Startup fails and the payload is kept (`CorruptedSave_FailsStartupAndKeepsPayload`) |
| `ProgressionService` | Defaults                                        | Logs, uses defaults (the next commit overwrites the slot)         |
| `ServiceStateService`| Defaults                                        | Logs, uses defaults                                               |

The profile behavior is deliberate (the nickname, skins and best score are not silently replaced), but it leaves the
player without a menu. See [KnownIssues.md](KnownIssues.md).

The `IOException: disk full` line in the editor console during EditMode runs comes from a test that simulates a
failing storage (`FailedWrite_DoesNotBlockLaterSaves`). It is expected output.

## Changing a format

Add fields with defaults and keep old ones readable. Do not change slot names or `PlayerPrefs` prefixes; they are the
user's data.
