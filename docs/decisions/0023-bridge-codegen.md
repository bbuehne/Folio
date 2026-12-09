# 0023. Bridge protocol: TypeScript types are the source; C# records are generated

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 3.1: the web layer talks to the host only through one typed message bridge,
"a versioned JSON schema shared as TypeScript types and generated/mirrored C#
records". Hand-mirrored types drift silently. Tools checked 2026-12-09 (npm and
NuGet registries): ts-json-schema-generator 2.10.0 (MIT), Ajv 8.20.0 (MIT),
quicktype 26.0.0 (Apache-2.0), NJsonSchema 11.6.2 (MIT).

## Decision

```
src/Folio.Web/src/protocol/*.ts          hand-written source of truth
  -> pnpm gen:bridge (ts-json-schema-generator, pinned devDependency)
src/Folio.Web/protocol/bridge.schema.json   committed
  -> dotnet run --project tools/Folio.BridgeGen
src/Folio.Core/Bridge/Generated/*.g.cs      committed, never hand-edited
```

- Protocol TS uses a deliberately small subset (interfaces, string-literal
  unions, arrays, optional fields, `type Int = number` mapped to `long`).
  BridgeGen fails with a clear error on anything else.
- Generated C#: sealed records, enums with JSON string converters, a message
  type registry, a System.Text.Json source-generated serializer context.
- Guards: CI regenerates both files and fails on `git diff --exit-code`;
  `tests/bridge-contract/*.json` golden envelopes are validated by Vitest
  (Ajv, dev only) and round-tripped by xUnit; `graphify affected` on a protocol
  type before dispatching work that changes it.
- Origin checks on both ends are part of the bridge (ARCHITECTURE 6.4).

## Consequences

- One place to change a message; both sides fail to compile or test when they
  disagree.
- An in-repo generator to maintain. If it grows past roughly 500 lines, switch
  to NJsonSchema's C# generator.
- Build order: schema generation needs Node, so .NET-only builds use the
  committed `.g.cs` files.

## Alternatives considered

- **quicktype (TS -> C#):** general-purpose output for unions and enums is
  harder to review and keep stable across versions.
- **NJsonSchema now:** heavier output than needed; kept as fallback.
- **C# as source:** the web side changes the protocol more often.
- **Hand-mirrored records:** drift.

## References

- SPEC 3.1, 3.4
- ARCHITECTURE 6.2, 6.3, 6.4, 6.8, section 11 item 10
- Beads: folio-7aq.1
- ts-json-schema-generator: https://github.com/vega/ts-json-schema-generator
- Registry checks: `npm view ts-json-schema-generator|ajv|quicktype version license`,
  https://www.nuget.org/packages/NJsonSchema
