# 0347. A reload never discards input: applied in the page first, taken into Core from the echo

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.3, folio-4mr

## Context

Every other Core change goes Core first, then `doc.applyEdits` (ADR 0122, 0131). For a reload that is unsafe: a
keystroke the page made before it saw the reload arrives as a `doc.changed` against a model Core no longer holds, and
the existing rule drops it (folio-4mr). For a user edit that is data loss. ADR 0131 asks that a reload be abandoned when
the buffer became dirty first.

## Decision

- `BridgeSession.ApplyReloadAsync(reloaded)` (behind the internal `IEditorPageLink`, set on the tab while a page is
  attached):
  - dirty buffer: `BufferDirty`, nothing sent;
  - no open page: Core takes the reload directly (the next `doc.open` carries it);
  - a doc.open, resync or other host edit in flight, or the page not yet at Core's snapshot: `Busy` (retried, ADR 0345);
  - same lines: Core takes it directly (the LF view does not change);
  - otherwise one `doc.applyEdits` with the line-diff edits (ADR 0344), `reason: reload`, `keepScroll: true`,
    `highlight: true` (false above 1,000,000 characters, so the page does not keep a second copy of a huge text for
    "What changed", ADR 0352), and `baseVersion` = Core's version. **Core is not changed yet.**
- The echo (`doc.changed` origin host for that batch) makes Core take the decoded disk document through
  `DocumentTabViewModel.ReplaceForExternalReload` (cause `ExternalReload`, ADR 0358) with the baseline set to it, so the tab
  is clean with the new disk hash.
- A user `doc.changed` that arrives while the reload is the only host batch in flight is applied normally (Core still
  holds the text it was made on) instead of being dropped. The page then answers the reload with `conflict`; the reload is
  abandoned and reported as `BufferDirty`, and the state machine shows the `Diverged` notice. No reopen, nothing lost.
- An explicit Reload (the user chose it and confirmed discarding edits) goes Core first through the same
  `ExternalReload` cause, which the page receives as a highlighted reload edit.

## Consequences

`BridgeSessionReloadTests` drive the race against the scripted page: the keystroke is kept, Core equals the page, no
reopen. Not verified in the real WebView2 app (no WPF or UI tests were run for this task). No bridge protocol change.