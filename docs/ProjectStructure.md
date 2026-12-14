# Project structure

## Top level

| Path                              | Purpose                                                                               |
|-----------------------------------|---------------------------------------------------------------------------------------|
| `Assets/_Project`                 | All first-party content                                                               |
| `Assets/UnityTemplates` (junction)| Shared modules from the sibling `UnityTemplates` repo, listed in `UnityTemplates.txt` |
| `docs`                            | Design (`GDD.md`) and engineering documents                                           |
| `Tools`                           | `build_web.py`, store screenshot and keystore scripts                                 |
| `ProjectSettings`, `Packages`     | Unity configuration                                                                   |

## `Assets/_Project`

| Folder          | Content                                                                                                    |
|-----------------|------------------------------------------------------------------------------------------------------------|
| `Runtime/Core`        | Pure rules and contracts. Subfolders by feature: `Movement`, `Planets`, `Food`, `Bots`, `Perks`, `World`, `Networking`, `Progression`, `Platform`, `Common`, `Contracts` |
| `Runtime/Gameplay`    | Networked actors and world views: `Player`, `Enemy`, `Comet`, `Planet`, `World`, `Hierarchy`, `Vfx`, `Border`, `Food` |
| `Runtime/Application` | `Match` (flow, player spawning, world init, run difficulty), `Food` (spawning, replication, rendering, loot), `Spawning` (comets, bots), `Pooling`, `Catalogs`, `Progression`, `Profile`, `Persistence` |
| `Runtime/Infrastructure` | `Networking`, `Input`, `Ads`, `Analytics`, `Audio`, `Loading`, `Mobile`, `PlayGames`, `Review`, `Settings` |
| `Runtime/UI`          | `Menu`, `HUD`, `Settings`, `Loading`, `Camera`, `Vfx`, `Common`, `Input`                                   |
| `Runtime/Bootstrap`   | `LifetimeScopes`, `ApplicationBootstrap`, `NetworkObjectDependencyInjector`, Web storage and localization |
| `Editor`              | Build tools, Android signing and version helpers, art and localization importers                           |
| `Tests/EditMode`      | Pure and service tests                                                                                     |
| `Tests/PlayMode`      | `GameFlow` (single-player match scenarios) and `Networking` (loopback NGO tests)                            |
| `Scenes`              | `Boot`, `MainMenu`, `Game` (the build order)                                                               |
| `UI`                  | UXML and USS grouped by screen, shared styles and panel settings in `UI/Shared`                            |
| `Prefabs`, `Art`, `Audio`, `Localization`, `Settings`, `AddressableAssetsData` | Assets                               |

## Where to put new code

- A rule that depends only on numbers and types goes to `Core`, with an EditMode test.
- A MonoBehaviour or NetworkBehaviour that lives in the arena goes to `Gameplay`.
- Something that coordinates a match or persists data goes to `Application`.
- Anything that touches NGO, UGS, input devices, ads or platform SDKs goes to `Infrastructure`.
- Screens, presenters and HUD go to `UI`. A presenter takes interfaces from Core, not views from other screens.
- Registration of any of the above goes to the matching scope in `Bootstrap/LifetimeScopes`.

## Moving or renaming

Move files together with their `.meta`. Keep script GUIDs, serialized field names, Addressables keys, network message
names and save slot keys unchanged, or write a migration. The namespace of moved gameplay files stays `PlanetIO`.
