# 0806. The host reads chunked page payloads as UTF-8 without pooled buffers

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-8gx.10; follows ADR 0803 (the host-to-page side)

## Context

ADR 0803 removed pooled buffers from what the host sends. The other direction was unchanged: a large page-to-host payload
(`doc.getText` before a save, a page-side paste) arrives as a carrier plus `transfer.chunk` events and was materialised
several times. `TransferAssembler` joined the chunk strings in a `StringBuilder`, made a string of it, encoded that string
again to UTF-8 for the SHA-256, then `BridgeEndpoint` parsed it with `JsonDocument.Parse(string)` (a rented UTF-8 copy and a
rented metadata buffer, both kept by `ArrayPool.Shared` afterwards), cloned the root element (another copy), and the
deserializer's `Utf8JsonReader.GetString` unescaped the long text into one more rented array of its length.

Measured in-process (`BridgeReceiveMemoryTests`: 52,000,000-character text with astral pairs, NUL, C0 controls, CR, LF,
CRLF, quotes, backslashes, BOM and U+2028, as a 72,000,026-character JSON payload through the real endpoint): 1,090 MiB
allocated and 260 MiB left on the heap after a full GC, beyond the result string itself.

WebView2's page-to-host message API gives only strings (`WebMessageAsJson`, `TryGetWebMessageAsString`; `AdditionalObjects`
carries files only, checked in the WebView2 reference), so every frame arrives as a .NET string and the wire format stays.

## Decision

- **Assembly to UTF-8.** When the last chunk arrives, `TransferAssembler` writes the chunks in order into one exactly sized,
  unpooled `byte[]` with a stateful UTF-8 encoder (the same bytes as `Encoding.UTF8.GetBytes` of the joined string, also when
  a pair spans two chunks or a surrogate is unpaired), checks the length and the SHA-256 over those bytes, and returns them in
  `TransferUpdate.PayloadUtf8` (`PayloadJson` decodes them on demand, for tests).
- **No JsonDocument.** `BridgeEndpoint` checks the bytes with a `Utf8JsonReader` pass (`PayloadJson.TryValidate`: the rules
  `JsonDocument.Parse` applies with default options) and keeps them; handlers and pending requests deserialize straight
  from the bytes (`PayloadJson.Deserialize`). Messages that fit `maxMessageBytes` still use the envelope's element.
- **Long escaped strings.** `PayloadJson`'s string converter, now used for reading as well, unescapes string values of at
  least 32 KiB of escaped UTF-8 itself: one counting pass, then one exactly sized string written by `string.Create`. Values
  that are not escaped, shorter, hold a `\u` escape of a surrogate (paired or not), or are invalid go through
  `Utf8JsonReader.GetString` as before. The converter also reads and writes dictionary keys as System.Text.Json does (the
  base class refuses them otherwise; `command.invoke` args and `log.write` context need them).
- **Raw unpaired surrogates.** A reassembled payload whose text has a raw unpaired surrogate now fails the transfer with
  `bad_request` after the hash check. JSON.stringify never writes one (it escapes lone surrogates), and the old path could
  not parse it either (System.Text.Json throws on invalid UTF-16, outside the endpoint's `JsonException` handler).

## Consequences

- Same probe after the change: 474 MiB allocated, 4 to 6 MiB left after a full GC (three runs each, Debug build; machine in
  docs/PERFORMANCE.md). What is left of the 474 MiB is the frames' own decoding (each chunk's envelope element and its data
  string, about 300 MiB for this payload), the one UTF-8 array (about 80 MiB) and the result (99 MiB).
- The wire format, chunking, the page and every result are unchanged. Tests compare every read with System.Text.Json's own
  (every BMP character, C0 controls, astral pairs raw and escaped, CR/LF/CRLF/NUL mixes, escapes only, threshold edges, lone
  surrogate escapes, dictionary keys) and round-trip the 52-million-character text exactly through the endpoint; the memory
  test fails at 640 MiB allocated or 64 MiB retained.
- Remaining copies: each frame's chunk still becomes a string before assembly. Decoding chunk data straight into the
  UTF-8 array would save about 140 MiB more for this payload; not done, it needs a reader for the chunk envelope that bypasses
  the generated envelope type.
