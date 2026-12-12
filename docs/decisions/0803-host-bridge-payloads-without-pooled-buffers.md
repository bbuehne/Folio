# 0803. Host bridge payloads are serialized without pooled buffers; long strings are escaped by Folio

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** folio-8gx.1 (M8 performance pass)

## Context

The M8 measurements found the Folio process at 2.4 to 2.7 GB private bytes with one 50 MB document open (3.3 GB after a
50 MB CSV). An in-process probe (real WebView2, `doc.open` of 50,000,000 UTF-16 units through `BridgeEndpoint`) showed
2,295 MiB allocated for that one message and 1,638 MiB of managed heap still in use after a full blocking GC, against
100 MB for the text itself.

The cause is `JsonSerializer.Serialize(payload, typeInfo)` on a payload with a 50 MB string: the default encoder escapes
non-ASCII, so the writer rents a `char[]` of up to six times the string's length for escaping and a pooled output buffer that
grows by doubling. Both are returned to `ArrayPool.Shared`, which keeps them per core and only trims them on later
gen-2 collections, and an idle Folio process runs none. Every large `doc.open`, every reload of a large file
(`doc.applyEdits` with the new text) and `diff.open` paid this.

## Decision

`Folio.Core.Bridge.PayloadJson.Serialize` replaces `JsonSerializer.Serialize` for every payload the host sends
(`BridgeEndpoint`: requests, events, `bridge.hello` and handler results):

- It serializes with options equal to the generated `BridgeJsonContext`'s (`WhenWritingNull`, nullable annotations, no
  duplicate properties, the generated metadata as resolver) into an `ArrayBufferWriter<byte>`: own arrays, not pooled, that
  become garbage.
- A `JsonConverter<string>` writes strings of at least 32 Ki characters itself: one counting pass, one exactly sized UTF-8
  array, `"` `\` and U+0000 to U+001F escaped (`\b \t \n \f \r`, else `\u00XX`), everything else (non-ASCII included) as
  plain UTF-8, written with `WriteRawValue(skipInputValidation: true)`. Shorter strings, and any string with an unpaired
  surrogate, use `Utf8JsonWriter.WriteStringValue` exactly as before.
- Envelopes, chunk carriers and everything the host receives are unchanged. The transfer's length and SHA-256 are computed
  over whatever JSON text is produced, so chunking and the page's integrity check are unaffected.

Result in the same probe: 688 MiB allocated, 102 MiB in use after a full GC (the text).

## Consequences

- The JSON for a long string differs in form (raw non-ASCII instead of `\uXXXX`) and decodes to the identical string; the
  page parses it with `JSON.parse`. Tests: every BMP character, the C0 controls and astral pairs round-trip exactly; short
  strings are byte-identical to the old output; unpaired surrogates take the old path and behave as before; a test run
  without parallel tests fails if serializing a 20-million-character payload leaves 120 MiB or more on the heap (the old
  path left 613 MiB).
- Receiving large text (`doc.getText`, a page-side paste) still goes through `System.Text.Json`'s reader and its pooled
  buffers; it is rare on the host and was not changed (folio-8gx.10). Done in ADR 0806.
