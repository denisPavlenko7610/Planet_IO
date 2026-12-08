# Platforms

## Android (primary)

- Touch controls first. Player-facing text describes touch, never keyboard.
- `MobileRuntimeService`: 60 fps in the arena, 30 fps in menus, quality level from the device tier, low-memory
  cleanup, sleep timeout off in the arena, two-press Back to leave a match and to quit.
- Online play: UGS Multiplayer Sessions and Relay over UnityTransport. Single-player is a local host.
- Ads: AdMob rewarded (continue, double dust) with UMP consent. Test ad units are used in debug builds.
- Play Games, review and interstitial/remove-ads code is present and stays dormant until the ids are filled in
  `PlatformServiceIds`.
- The Android build bumps the version code by itself. The signing password is entered by the user in the editor window,
  never by tooling.

## WebGL

Build with `py -3 Tools/build_web.py` (see README). Differences, all selected by `UNITY_WEBGL && !UNITY_EDITOR`:

| Area          | Web behavior                                                                                         |
|---------------|------------------------------------------------------------------------------------------------------|
| Modes         | Single-player only: `SinglePlayerTransport`, the online button is hidden                              |
| Saves         | `BrowserSaveStorage` over `PlayerPrefs`; writes start immediately (see [Persistence.md](Persistence.md)) |
| Ads           | `UnavailableAdsService`: Continue and Double Dust are never offered                                   |
| Audio         | Addressable music service is not registered; music, haptics and language settings are hidden          |
| Localization  | English only (`WebEnglishLocalizationProvider`)                                                       |
| Addressables  | No background warm-up download                                                                        |

## Verification state

The Editor compile, EditMode tests and PlayMode tests run on the desktop editor. No Android device run and no WebGL
build or browser run were performed in the stabilization pass ([RefactoringReport.md](RefactoringReport.md)). Treat both
platforms as unverified until a device and a browser pass are done.

## Checklist before a release

1. Android: install the build, play single-player, host, join by code, quick play, background and resume mid-match,
   kill the app mid-match, rewarded continue, rewarded double dust, Back button behavior.
2. Web: load, play a full run, reload the tab and check that progress and settings persisted, resize the window,
   check the loading and defeat screens.
3. Both: airplane mode during a match, host leaves, guest leaves, rapid menu start/cancel/start.
