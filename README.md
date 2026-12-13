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
- [Known issues](docs/KnownIssues.md) and the [stabilization report](docs/RefactoringReport.md).

## Shared modules

Planet_IO links selected runtime/editor folders from the sibling UnityTemplates checkout through Windows junctions. The units are listed in `UnityTemplates.txt`; run `../UnityTemplates/Tools/Link-UnityTemplates.ps1` before opening a fresh
checkout. Junctions use the sibling working tree, including local edits. To reproduce a build, record the exact Git
revisions of both projects and use clean checkouts.

Unity 7 a23 uses the built-in script compiler for this project. Its experimental MSBuild pipeline writes
generated projects into the junction targets, where an open UnityTemplates project can also regenerate them.
The **Disable MSBuild Compilation** option is stored in `ProjectSettings/EditorSettings.asset`.
Keep Addressables at 4.2.0 while the linked `RD.Addressables` assembly excludes 5.0.0 and later.
