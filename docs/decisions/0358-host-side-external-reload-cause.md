# 0358. Host side: `DocumentChangeCause.ExternalReload` is what makes the reload edit highlighted

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.7 (the page and the bridge session); the state machine is folio-e33.3.

## Decision

- `BridgeSession` already turns every Core-side text change into one `doc.applyEdits` (ADR 0122), choosing the reason from the cause: `Reverted` and `Reopened` are `revert`, everything else `reload`.
  A new enum value **`DocumentChangeCause.ExternalReload`** (the text was replaced by what another program wrote and Folio reloaded it on its own, SPEC 5.4) maps to `reason: reload`
  with **`highlight: true`**; every other cause still sends `highlight: false`. `keepScroll` stays true for all.
- `PushCoreChangeAsync(reason, highlight = false)` carries the flag. Nothing else in the session changed: the echo, the pending batch queue, `conflict` and reopen handling are the same, and the
  catch-up push after `NotifyDocumentOpened` is not highlighted (the page has just loaded the older snapshot; that is not a reload the user should be told about).
- **The seam for the state machine:** `DocumentTabViewModel.ReplaceForExternalReload(TextDocument next)` (internal) swaps the snapshot and raises `DocumentChanged` with `ExternalReload`. It does **only** that.
  The state machine (folio-e33.3) must call it after it has read and decoded the file and decided to reload a clean document; the baseline, the dirty flag, `diskHash`, the external-change marker and
  the autosave block remain its work, and it may extend or replace this method (the one-line enum value is the part the bridge depends on). If it already adds a tab method with another name, call `Replace(next, DocumentChangeCause.ExternalReload)` there and delete mine.
- Not done here: reload decisions, change monitoring, banners, settings.

## Tests

`BridgeSessionTests`: an automatic reload sends one `doc.applyEdits` with `Reason = Reload`, `Highlight = true`, `KeepScroll = true`, only the changed line, and the echo is not applied twice (CRLF kept in Core);
another Core-side edit sends `Highlight = false`.
