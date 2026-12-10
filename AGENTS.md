# AGENTS.md

## Language

- Write everything in English except localization: the GDD, docs, this file, commit messages, test names and assertion
  messages.
- Other languages belong only in localization data (`Assets/_Project/Localization/UIStrings.csv` and the generated
  tables).

## Code formatting

- Use tabs for indentation in C# files, with a tab width of 4, as specified in `.editorconfig`.
- When adding or editing C# code, use tabs even if nearby legacy code uses spaces. Avoid reformatting unrelated lines.
- Separate logical blocks of code with a blank line: between members, between groups of statements, after a closing
  brace of an `if`, `for`, `foreach`, `while`, `switch` or `try` block, and before `return`. Do not pack code into a
  solid wall of lines.
- Declare locals with explicit types, never `var`, even when the type is obvious from the right-hand side.
- Apply both rules to code you add or edit. Do not reformat untouched lines to satisfy them.

## Design source of truth

- [docs/GDD.md](docs/GDD.md) holds the target design and implementation status. Change the GDD first, then the code.
- When the GDD is silent or a call is contested, follow best practice from .io games, with Slither.io as the main
  reference (then agar.io, Wormate.io, Snake.io). Adapt it to planets, moons and gravity, and record the decision in the
  GDD (section 5).
- If a decision departs from Slither.io practice, record the reason next to the mechanic in the GDD.
- [docs/GDD.md](docs/GDD.md) is ~141 KB: search the heading or mechanic name and read only that section, and read the
  whole file only for a design-wide change. `docs/Architecture.md`, `CodingStandards.md`, `Testing.md` and
  `KnownIssues.md` are small and can be read in full. Re-read the exact section before editing it and never cite a file
  you only searched.

## Guardrails

- Movement speed does not depend on size; the test `Speed_BigPlanetsAreNeverFasterThanSmallOnes` guards this. Do not
  weaken it without a GDD decision.
- Put movement, size, camera and food rules in pure classes under `Runtime/Core` with EditMode tests.
- After changing size, speed, zoom or the magnet, re-measure the growth pace from GDD section 4 in a playtest.

## Architecture and lifecycle

- Layer rules, composition and the documented statics are in [docs/Architecture.md](docs/Architecture.md); read it before
  adding a reference between assemblies. `RuntimeSourceRulesTests` enforces that Core stays free of Netcode, VContainer,
  scenes and Unity Services, and that scene-wide object lookups stay out of runtime code.
- Use constructor injection for services. Give every wait on an external system a timeout and every async result an
  owner check. Fire-and-forget calls must catch and log their own exceptions
  ([docs/CodingStandards.md](docs/CodingStandards.md)).
- Pools only create objects; the spawner sets state, then activates.
- The world day comes from the host (`NetworkWorldReadyState.WorldDay`). Bump `RoomRules.ProtocolVersion` when peers of
  different builds cannot play together.
- Do not add code comments or XML docs. Put explanations in `docs/`.
- Do not commit unless asked, and do not add co-author trailers.
- Test commands and fixtures are in [docs/Testing.md](docs/Testing.md). Open risks and remaining work are in
  [docs/KnownIssues.md](docs/KnownIssues.md).

## Asset selection

- First search the project for existing assets and use suitable ones. Only if none fits should you download free assets that match the project's needs and visual direction; verify from the authoritative source that the license permits commercial use, and retain required attribution and license records.
