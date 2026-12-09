# 0045. Bridge transfers: envelope-level chunking, 128 Ki chunks, ordered delivery

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0024 caps a bridge message at 1 MiB and chunks larger payloads. It describes the carrier as
`{kind:"chunked", ...}` placed where inline text would be, with 512 Ki UTF-16 chunks. Building
it (folio-7aq.1) showed three problems:

- A marker object inside the payload makes every payload type a union, which is outside
  BridgeGen's subset (ARCHITECTURE 6.8). The C# records would need a hand-written case.
- A chunk of 512 Ki units can exceed 1 MiB on its own. JSON escaping of control characters
  writes 6 bytes per unit (`\u0001`), and System.Text.Json escapes every non-ASCII character as
  `\uXXXX` by default. So 512 Ki units can become 3 MiB.
- ADR 0024 does not say what happens to messages that arrive while a transfer is incomplete.

## Decision

- **Carrier:** any envelope may carry `transfer: {transferId, totalLength, chunkCount, sha256}`
  instead of `payload`. `totalLength` counts UTF-16 units of the payload JSON. `sha256` is the
  SHA-256 of its UTF-8 bytes, as lowercase hex. Transfer ids are `ht-<n>` from the host and
  `wt-<n>` from the page. A transfer is used only when the whole envelope would exceed
  `maxMessageBytes` (1 048 576 UTF-8 bytes).
- **Chunks:** `transfer.chunk` events `{transferId, index, data}` with at most
  `chunkChars` = 131 072 units of the payload JSON. That is 768 KiB even at 6 bytes per unit,
  so every chunk envelope fits the cap. A chunk never ends between the two halves of a surrogate
  pair; such a chunk is one unit shorter. The receiver accepts chunks in any order. It rejects
  duplicate, out-of-range or overlong chunks, checks length and SHA-256, and only then parses
  the payload.
- **Order:** the receiver handles messages in arrival order. A message after an incomplete
  carrier waits until that transfer completes or fails. Only `transfer.chunk` events pass the
  queue.
- **Limits:** `maxTransferChars` = 256 Mi units buffered in total, at most 16 open transfers,
  and 10 s idle timeout per transfer (`transferIdleTimeoutMs`). On a failure, a chunked
  request is answered with the error code (`bad_request`, `too_large`, `timeout`). A chunked
  response fails the pending request. A chunked event is logged and dropped.
- **Oversized single message:** refused with `too_large` (answered if it is a readable request).
- **Shared buffers:** still not used. In-process measurements on the development machine
  (2026-12-09, 50 000 033-unit document with CRLF, non-ASCII and emoji) are below. They exclude
  WebView2's own IPC, which cannot be measured without the control (folio-7aq.2).

  | Step | Host (.NET 10, Release) | Page (Node 24 V8) |
  |---|---|---|
  | Send: serialize, split and hash, frame | 0.40 to 0.52 s, 436 chunks, largest frame 140 KB | 0.38 to 0.41 s, 403 chunks |
  | Receive: decode, reassemble and hash, parse | 0.23 to 0.49 s | 0.13 to 0.17 s |

## Consequences

- Payload types stay plain records; any message type can be chunked without schema changes.
- A stalled transfer delays later messages by up to 10 s; that is the price of ordering.
- folio-7aq.2 must post from the UI thread but serialize off it, and must measure the real
  50 MB open end to end. If it misses the "no freeze" goal, adopt `PostSharedBufferToScript`
  for host-to-page in a new ADR.

## Alternatives considered

- **Marker object inside the payload (ADR 0024 as written):** needs union types in the
  generated records.
- **512 Ki chunks with a byte check:** chunks would need splitting by bytes after escaping,
  which differs between JSON writers.
- **Process messages as they arrive, transfers out of band:** simpler, but `doc.changed` after
  a chunked `doc.changed` would be applied out of order.

## References

- ARCHITECTURE 6.5; ADR 0024 (amended here); SPEC 5.10; Beads folio-7aq.1, folio-7aq.2.
- `src/Folio.Core/Bridge/Transfers.cs`, `src/Folio.Web/src/bridge/transfer.ts`,
  `tests/bridge-contract/transfer/doc.getText.chunked.json`.
- System.Text.Json default escaping: https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/character-encoding
