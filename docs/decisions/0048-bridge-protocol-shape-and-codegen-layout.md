# 0048. Bridge v1 protocol shape and codegen layout (deviations from ARCHITECTURE 6.6 to 6.8)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ARCHITECTURE 6.6 lists the M1 messages as summaries; 6.8 sketches file paths and the BridgeGen
subset. Turning them into types that generate clean C# (folio-7aq.1) needed several small
choices. ARCHITECTURE.md was not edited by this task; this ADR records where the code differs.

## Decision

- **Paths:** the source is `src/Folio.Web/src/bridge/protocol.ts` (one file, not
  `src/protocol/*.ts`). The schema is `src/Folio.Web/src/bridge/generated/bridge.schema.json`.
  The C# goes to `src/Folio.Core/Bridge/Generated/` (namespace `Folio.Core.Bridge.Protocol`).
  One command regenerates both: `pnpm --dir src/Folio.Web run gen:bridge`.
- **Catalogue in the types:** `ProtocolMap` carries kind, direction, milestone, payload, result
  and `timeoutMs` as literal types. Constants live in `ProtocolConstants` as literal types.
  BridgeGen emits `ProtocolConstants`, the `BridgeMessages` registry (6.8 called it
  `MessageTypes`) and the serializer context. The page's `MESSAGES` is checked against
  `ProtocolMap` by the compiler and against the schema by a test.
- **Shapes changed from 6.6:** `newLineEol` is `"lf" | "crlf"`, not the raw strings (enum
  member names). `doc.open` returns `{version}`, not `{}`, so the host learns the model's
  version. `view.state` is `{docId, state: EditorViewState}`, the same type as
  `doc.open.viewState`. `command.invoke.args` and `log.write.context` are
  `Record<string, string>` (6.8 allowed `Record<string, unknown>` only for `details`).
  `ErrorCode` is a named union with `@fallback "internal"`.
- **Integers:** `Int` carries `@asType integer`, so the schema says `integer` and both Ajv and
  the C# `long` reject fractions.
- **Handshake:** nothing but `bridge.hello` is accepted before it succeeds. A second hello
  (page reload) fails the host's pending requests with `cancelled`. Handlers start in arrival
  order on both sides. The page's public API is `connect`, `emit`, `on` and `handle`. A typed
  `request()` for page-to-host requests arrives with the first one after `bridge.hello` (M2,
  for example `link.open`).
- **BridgeGen size:** 648 lines with comments, above the roughly 500 lines at which 6.8 names
  NJsonSchema as the fallback. It stays because its output is small and reviewable and it fails
  on anything outside the subset (tested). Revisit if M2 messages need new constructs.

## Consequences

- ARCHITECTURE 6.5 to 6.8 should be updated by its owner to match (paths, `transfer` field from
  ADR 0045, shapes above).
- Adding a message means editing `protocol.ts`, `MESSAGES` in `catalogue.ts`, adding golden
  files, and regenerating. The compiler and the tests catch omissions.

## Alternatives considered

- **Keep the 6.6 shapes verbatim:** `"\n"` as an enum value and unions in payloads do not map
  to readable C# enums and records.
- **NJsonSchema now:** a NuGet dependency and generated code style that is harder to keep
  stable; not needed at the current size.

## References

- ARCHITECTURE 6.3, 6.6, 6.7, 6.8; ADR 0023, 0024, 0045; Beads folio-7aq.1.
- ts-json-schema-generator `@asType` and extended JSDoc: https://github.com/vega/ts-json-schema-generator
