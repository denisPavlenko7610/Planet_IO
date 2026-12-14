# Coding standards

[AGENTS.md](../AGENTS.md) is the short version. This page adds the reasoning and the patterns used in the code base.

## Language and format

- English everywhere except localization data (`Assets/_Project/Localization/UIStrings.csv` and generated tables).
- Tabs, tab width 4 (`.editorconfig`). Explicit local types, no `var`. Blank lines between members, between statement
  groups, after a closing brace of a block and before `return`.
- Apply these rules to code you touch. Do not reformat untouched lines.
- No code comments or XML documentation. Names carry the meaning; behavior that is not obvious goes into the GDD or
  these documents.

## Naming

- Types: `PascalCase`; interfaces `IThing`; private fields `_camelCase`; constants `PascalCase`.
- Async methods end in `Async` and return `Awaitable` or `Awaitable<T>`.
- Boolean members read as facts: `IsSpawned`, `CanStartSession`, `HasMarker`.
- One public type per file, file named after the type. Partial classes are named `Type.Aspect.cs`.
- Namespaces: `PlanetIO` for Core, Gameplay and Application code; `PlanetIO.UI.*`, `PlanetIO.Bootstrap` and
  `PlanetIO.Infrastructure.*` per subfolder in those assemblies. Do not change a namespace without a reason; it is not a
  serialized value, but renames cause noisy diffs.

## Classes

- Prefer a small class with one reason to change over a partial class that hides size. Partials are acceptable for a
  MonoBehaviour that must stay one component (`Player.*`, `PlanetBody.*`), not for services.
- Constructor injection for services. Method injection (`[Inject] Construct`) only for MonoBehaviours that Unity creates.
- Validate constructor arguments with `ArgumentNullException` for services that tests or scopes construct.
- No new interface for a single implementation unless a test double or a platform switch needs it.

## Async

- Use `Awaitable`. Cancel with a `CancellationToken` owned by the thing that starts the work.
- A fire-and-forget call (`_ = SomethingAsync();`) is allowed only if the method catches and logs its own exceptions
  (`UnityLogger.LogException`) and treats `OperationCanceledException` as normal.
- Every wait on an external system has a timeout. Never wait on a flag forever.
- A result that arrives after its owner moved on (new attempt, disposed service) must clean up after itself and stop.

## Lifetime

- Subscribe and unsubscribe in matching pairs in the same class. Prefer `Start`/`Dispose` of the owning entry point.
- `Dispose` must be safe to call twice.
- Statics need a documented owner and a reset ([Architecture.md](Architecture.md)).
- Pools create; spawners activate. Never activate an object before its state is set.

## Performance

- No scene-wide lookups at runtime (enforced by `RuntimeSourceRulesTests`).
- No allocations per frame in `Update`, `FixedUpdate` or `Tick`: reuse lists and arrays.
- Physics queries use non-allocating overloads with a reusable buffer.

## Network and save compatibility

- Do not rename serialized fields, save slot keys, network message names or `[Rpc]` signatures casually.
- Bump `RoomRules.ProtocolVersion` when peers of different builds cannot play together.
- Save formats change by adding fields with defaults; see [Persistence.md](Persistence.md).
