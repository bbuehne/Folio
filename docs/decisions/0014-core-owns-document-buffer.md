# 0014. Core owns the authoritative document; Monaco is the in-page linearization point

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Text lives in two places: Folio.Core (save, hot exit, change detection) and
the Monaco model in a WebView2 page (typing, undo). One of them must be
authoritative, and edits from both sides (user typing, host reloads, per-hunk
accepts) must not race. SPEC 5.1 (hot exit, crash safety), 5.3 (exact
preservation) and 5.4 (diffing against disk) all need the text in Core.

## Decision

- Core holds the authoritative buffer and metadata for every open document,
  whether or not a page is attached.
- While a page is attached, **every text change is applied in the Monaco model
  first** and reaches Core as `doc.changed`. Host-initiated changes (reload,
  revert, EOL change, accept hunk) are sent as `doc.applyEdits` with a
  `baseVersion`; the page applies them only if its model is still at that
  version, otherwise it answers `conflict` and Core recomputes.
- With no attached page (restored but never activated tab), Core edits directly;
  the page gets the current text in `doc.open` when it attaches.
- One writer at a time, one ordering point, no operational transform.

## Consequences

- Hot exit and crash recovery never wait on a WebView; a renderer crash loses
  nothing Core already mirrored.
- Save is "flush, compare hash, encode from Core" (ADR 0015).
- Every host edit needs the conflict/retry path; folio-7aq.1 and the
  ViewModels `BridgeSession` tests cover it with scripted sequences.
- Relies on WebView2 delivering page-to-host messages in order (documented
  for `postMessage`/`WebMessageReceived`).

## Alternatives considered

- **Monaco authoritative, Core pulls on save:** hot exit and crash safety
  depend on a live page; 50 MB pulls on every save.
- **Core authoritative with OT/CRDT merging:** much more code for a single-user
  editor with one page per document.

## References

- SPEC 5.1, 5.3, 5.4, 5.10
- ARCHITECTURE 4.1, 4.3, 4.4, section 11 item 1
- Beads: folio-72m.1, folio-7aq.1, folio-7aq.3, folio-72m.7
- WebView2 web messaging: https://learn.microsoft.com/en-us/microsoft-edge/webview2/how-to/communicate-btwn-web-native
- `WebMessageReceived`: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.webmessagereceived
