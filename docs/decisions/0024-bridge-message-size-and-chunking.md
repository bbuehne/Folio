# 0024. Bridge messages capped at 1 MiB; larger payloads are chunked

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.10 requires opening a 50 MB text file without freezing. Document text
crosses the bridge on open, resync and large pastes. No documented per-message
size limit was found for `PostWebMessageAsJson` / `chrome.webview.postMessage`.
WebView2 also offers `PostSharedBufferToScript` (host to page only; a shared
memory `ArrayBuffer`, recommended for trusted pages).

## Decision

- Folio's own limit: **1 MiB of serialized JSON per message**, a constant in
  the protocol package.
- Larger text uses a transfer: the carrying message holds
  `{kind:"chunked", transferId, totalLength, chunkCount, sha256}`, followed by
  `transfer.chunk` events of 512 Ki UTF-16 chars each. The receiver reassembles,
  checks length and SHA-256, then processes the carrying message. Missing chunks
  after a timeout fail the operation with `timeout`.
- Shared buffers are not used in v1. folio-7aq.1 measures a 50 MB open with
  chunking and adopts `PostSharedBufferToScript` for host-to-page only if
  chunking misses the "no freeze" goal.

## Consequences

- No single message can stall the UI thread for long; the limit is testable.
- Page-to-host always chunks (no shared-buffer equivalent in that direction).
- The 1 MiB and 512 Ki numbers are guesses to be tuned by measurement.

## Alternatives considered

- **No limit, one big message:** untested behavior at 50 MB, likely UI stalls.
- **Shared buffers from the start:** more code and lifetime handling
  (`releaseBuffer`) before knowing it is needed.

## References

- SPEC 5.10
- ARCHITECTURE 6.5, section 11 item 11
- Beads: folio-7aq.1
- PostSharedBufferToScript: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.postsharedbuffertoscript
- Web messaging: https://learn.microsoft.com/en-us/microsoft-edge/webview2/how-to/communicate-btwn-web-native
