# 0046. Bridge validation: the host checks payloads, the page checks envelopes; strings are well-formed

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ARCHITECTURE 6.2 says both sides ignore unknown fields and answer schema violations with
`bad_request`. It does not say which side validates what. The host is the trust boundary: it
owns files and the page runs web content. The page and the host ship together (6.3).

JavaScript strings may hold lone surrogates (Monaco models can contain them). `JSON.stringify`
writes them as `\udXXX` escapes. Tests in `BridgeEndpointTests` show that System.Text.Json
rejects such an escape when reading a string. When writing, it replaces a lone surrogate with
U+FFFD. `TextDocument.ComputeLfNormalizedSha256()` and `TextEncoder` also treat lone
surrogates as U+FFFD.

## Decision

- **Host:** validates every envelope (`EnvelopeCodec`), then deserializes the payload into the
  generated records. `required` members, `RespectNullableAnnotations`, no duplicate properties,
  generated enum converters and integer types enforce the schema. A failure gives
  `bad_request` for requests and a dropped event with a warning. Unknown error codes read as
  `internal`.
- **Page:** validates the envelope with the same rules (`decodeEnvelope`, mirroring
  `EnvelopeCodec.Validate`) and requires payloads to be JSON objects. It trusts payload contents
  from the host and does not ship a schema validator. Vitest checks every golden payload against
  the committed schema with Ajv instead.
- **Unknown fields:** ignored on both sides. The schema is generated with
  `additionalProperties: true`, and the generated records skip unknown properties
  (System.Text.Json default, kept by BridgeGen; the `tolerant/` goldens test it). An explicit
  `null` in an optional envelope field means absent on both sides.
- **Well-formed strings:** before sending, the page replaces every lone surrogate in every
  string value with U+FFFD (`toWellFormed` in `text.ts`). This is the same value the host's
  hash and its UTF-8 save would produce. Property names are not rewritten; protocol property
  names are ASCII.

## Consequences

- A host bug that sends a malformed payload reaches page handlers unchecked; golden tests and
  the generated host records are the guard.
- Typing in the editor can never break the bridge with a lone surrogate. The text the host
  receives differs from Monaco's model only where it was not valid Unicode anyway.
  `doc.flush` hashes on both sides agree.
- folio-7aq.3 must send Monaco text only through `BridgeClient`, never by its own serializer.

## Alternatives considered

- **Ajv on the page at run time:** adds a dependency and per-message cost on the UI thread. It
  would only catch host bugs that tests already cover.
- **Reject lone surrogates on the page:** a user could not save text Monaco accepted.
- **Custom host string converter accepting lone surrogates:** the text could not be saved as
  UTF-8 losslessly anyway.

## References

- ARCHITECTURE 6.2, 6.3; ADR 0023; ADR 0034 (U+FFFD in the flush hash); Beads folio-7aq.1, folio-7aq.3.
- `src/Folio.Web/src/bridge/envelope.ts`, `text.ts`; `src/Folio.Core/Bridge/EnvelopeCodec.cs`;
  `tests/bridge-contract/invalid.json`, `tolerant/`.
- Well-formed JSON.stringify (lone surrogates escaped): https://tc39.es/proposal-well-formed-stringify/
