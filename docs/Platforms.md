# Platforms

## Android (primary)

- Touch controls first. Player-facing text describes touch, never keyboard.
- `MobileRuntimeService`: 60 fps in the arena, 30 fps in menus, quality level from the device tier, low-memory
  cleanup, sleep timeout off in the arena, two-press Back to leave a match and to quit.
- Desktop and WebGL: `GameSettingsApplier` applies the persisted VSync toggle and FPS limit (default 60; VSync on by
  default on WebGL). Mobile ignores both.
- Online play: UGS Multiplayer Sessions and Relay over UnityTransport. Single-player is a local host.
- Ads: AdMob rewarded (continue, double dust) with UMP consent. Test ad units are used in debug builds.
- Play Games, review and interstitial/remove-ads code is present and stays dormant until the ids are filled in
  `PlatformServiceIds`.
- Every player build increments the patch component of the app version shown in the main menu. The Android release
  command separately bumps the Android version code. The signing password is entered by the user in the editor window,
  never by tooling.

## WebGL (CrazyGames)

- Single-player bot arena only, through NGO's Single Player Transport. Online rooms are Android-only.
- Desktop browsers steer with the mouse, WASD or the arrow keys and boost with Space. Mobile browsers use touch.
- No ad SDK: `AdPolicy` and `NoAdsRewardedService` apply on WebGL as on Windows (rewarded actions are free, no double
  stardust button, skins unlock with stardust only). Rebuild and re-check in a browser after this change.
- No music or third-party ads for Basic Launch. Build and hosting steps are in the [README](../README.md).
- Behavior and the last browser check are in [GDD.md](GDD.md) section 8.

## WebGL (itch.io)

- Same single-player WebGL build as CrazyGames. Package the newest `Builds/WebGL/PlanetIO-Web-*` folder with
  `py -3 Tools/package_itch.py [build folder]`; it writes `Builds/WebGL/PlanetIO_<version>_itch.zip` with `index.html`
  at the archive root (itch.io requires this), uncompressed entries so the Brotli files are not recompressed.
- Brotli stays on and Decompression Fallback stays off: itch.io sets `Content-Encoding` for `.br` files. If the page
  hangs on load, rebuild with Decompression Fallback on.
- Project page: Kind of project HTML, upload the zip with "played in the browser", embed 960 x 600, enable
  fullscreen and mobile friendly, keep Draft visibility until the browser check passes. `SharedArrayBuffer` is not
  needed (threads are off).
- Not done yet: page creation, upload and a browser check on itch.io.

## Windows (Microsoft Store)

- The solo menu and desktop controls follow WebGL; Windows uses its native asset settings.
- Build in an isolated staging project with `py -3.14 Tools/build_windows.py`. Each invocation creates a new folder
  and log under `Builds/Windows`. The staged project's version is incremented by the player build processor; update
  the source version between release builds so submitted package versions increase.
- Partner Center product "Planet IO" (MSIX or PWA game) was reserved on December 15, 2026. Store ID 9NTTMT3JNNTC;
  Identity/Name `RDragon.PlanetIO`; Identity/Publisher `CN=3453C4D2-B172-4791-BA2C-11EAB2D8A94A`;
  PublisherDisplayName `RDragon`. The reservation expires after three months without a submission.
- Package the newest Windows build with `py -3.14 Tools/package_msix.py [build folder]`. It needs Pillow and the Windows
  SDK `makeappx.exe`, writes `Builds/Windows/PlanetIO_<version>.0_x64.msix`, and leaves the package unsigned because
  the Store signs it on submission. Version comes from `bundleVersion` with a trailing `.0` (the Store reserves the
  last part).
- The EXE output is not a Store package. MSIX identity and publisher must match Partner Center, and the player and
  package need installation and gameplay checks before submission.

## Verification state

- Desktop Editor: full EditMode and PlayMode suites pass (see [Testing.md](Testing.md)).
- WebGL: browser run on December 10, 2026 (GDD section 8).
- Android device run and a real UGS and Relay session: not done yet.
- Windows player and MSIX package: not yet verified.

## Checklist before a release

1. Android: install the build, play single-player, host, join by code, quick play, background and resume mid-match,
   kill the app mid-match, rewarded continue, rewarded double dust, Back button behavior.
2. Network: airplane mode during a match, host leaves, guest leaves, rapid menu start/cancel/start.
3. WebGL: load in a desktop and a mobile browser, play to defeat, Play Again, reload and check the saved best score.
