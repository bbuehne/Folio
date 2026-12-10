# 0245. Minimal page-to-host request helper

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.15.

## Decision

- `BridgeClient.request(type, payload, options)`, typed by `PageCallType` (every page request except `bridge.hello`), is the first page-to-host request helper.
  It was added because `clipboard.pasteImage` needs it. It asserts the client is ready and reuses the pending-request machinery (timeouts, chunking).
- folio-7aq.5 may add a similar helper for its own messages; the orchestrator should reconcile the two into one.
- Editor helpers are gated on the document: the page ignores `editor.action` for another `docId`, and host handlers answer NotFound for a foreign `docId`.
