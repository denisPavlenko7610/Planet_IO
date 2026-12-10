# Platforms

## Android (primary)

- Touch controls first. Player-facing text describes touch, never keyboard.
- `MobileRuntimeService`: 60 fps in the arena, 30 fps in menus, quality level from the device tier, low-memory
  cleanup, sleep timeout off in the arena, two-press Back to leave a match and to quit.
- Online play: UGS Multiplayer Sessions and Relay over UnityTransport. Single-player is a local host.
- Ads: AdMob rewarded (continue, double dust) with UMP consent. Test ad units are used in debug builds.
- Play Games, review and interstitial/remove-ads code is present and stays dormant until the ids are filled in
  `PlatformServiceIds`.
- Every player build increments the patch component of the app version shown in the main menu. The Android release
  command separately bumps the Android version code. The signing password is entered by the user in the editor window,
  never by tooling.

## Verification state

The December 8 stabilization pass verified the desktop Editor. See [RefactoringReport.md](RefactoringReport.md).

## Checklist before a release

1. Android: install the build, play single-player, host, join by code, quick play, background and resume mid-match,
   kill the app mid-match, rewarded continue, rewarded double dust, Back button behavior.
2. airplane mode during a match, host leaves, guest leaves, rapid menu start/cancel/start.
