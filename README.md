# Planet_IO

IO game inspired by Slither.io, but with a different growth and survival loop.

Players grow by collecting food and absorbing smaller planets. Movement speed stays independent of size; boost, moons and gravity add tactical choices.

[![YouTube](https://img.youtube.com/vi/tnb7x_KoMl0/maxresdefault.jpg)](https://youtu.be/tnb7x_KoMl0)

[![YouTube](https://img.shields.io/badge/YouTube-Watch%20Video-FF0000?style=for-the-badge&logo=youtube&logoColor=white)](https://youtu.be/tnb7x_KoMl0)
## Technologies

- Unity 7 (7000.0.0a23): core engine, scenes, physics, rendering, and gameplay loop.
- Unity Netcode for GameObjects: multiplayer synchronization, player spawning, and networked gameplay state.
- Addressables: local content catalog and preloaded audio bundle.
- VContainer: lightweight dependency injection for scene scopes and service composition.
- Awaitable: async scene flow and gameplay routines without UniTask.
- Input System: keyboard, mouse, and touch input handling.
- URP: rendering pipeline for 2D visuals and post-processing setup.

## Documentation

- [GDD and development plan](docs/GDD.md): vision, moons, gravity, evolution tiers, progression and roadmap.
- [Architecture](docs/Architecture.md), [project structure](docs/ProjectStructure.md) and
  [code reading guide](docs/CodeReadingGuide.md): start here to read the code.
- [Lifecycle](docs/Lifecycle.md), [networking](docs/Networking.md), [persistence](docs/Persistence.md) and
  [platforms](docs/Platforms.md): how a session, a match, saves and each platform behave.
- [Gameplay systems](docs/GameplaySystems.md), [coding standards](docs/CodingStandards.md) and
  [testing](docs/Testing.md).
- [Known issues](docs/KnownIssues.md) and the [refactoring report](docs/RefactoringReport.md).

## Shared modules

Shared modules come from the sibling `UnityTemplates` repository. Clone it next to this one and run
`../UnityTemplates/Tools/Link-UnityTemplates.ps1`: it links the `Runtime` and `Editor` folders of the modules listed in
[UnityTemplates.txt](UnityTemplates.txt) into `Assets/UnityTemplates` as directory junctions.

## WebGL build

With Python 3.12 or later, Unity CLI and the project's Web Build Support module installed, run
`py -3 Tools/build_web.py` from the project root. It builds from a temporary copy of the project
and the current UnityTemplates checkout. The build and its Unity log are written to `Builds/WebGL`.
Serve the output over HTTP with `Content-Encoding: br` for Brotli files and
`Content-Type: application/wasm` for the Wasm file.
