# 0506. Opening a Find in Files match: the window's open path, then view.reveal at the match

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.6

## Context

Activating a match must open the file (or activate its tab) and show the match in the editor. The bridge's host-to-page
`view.reveal { docId, line, column? }` (M1) moves the caret and centres the line; it has no end position. This task may not
change the bridge schema.

## Decision

- The match's file opens through `WindowViewModel.OpenDocumentAsync`, the File > Open path: a file open in any window is
  activated there, never opened twice; loading is asynchronous, and binary or too-large files show the usual message.
  Nothing is read on the UI thread.
- `DocumentTabViewModel.RequestReveal(line, column)` stores the position; `BridgeSession` sends it as `view.reveal` with the
  column once the editor is ready (at once for an open editor, after `doc.open` for a new tab) and clears it. A repeat of the
  same position is sent again. `PendingRevealLine` (the `--line` path) still sends no column.
- The caret goes to the **start** of the match (1-based line, UTF-16 column, ADR 0502) and the line is centred. The match is
  **not selected**: that needs `endLine`/`endColumn` on `view.reveal`, a bridge schema change filed as folio-y2u.11.
- A tab showing only the rendered view is switched to Split first, so the editor (and the revealed line) is visible.
- A file changed since the search may have the match elsewhere; the page clamps the position to the document
  (`validatePosition`). The results are not refreshed automatically.

## Consequences

- The FlaUI smoke test checks the caret through the status bar ("Ln 4, Col 7") after invoking a match.
- **Amended by ADR 0532 (folio-y2u.11):** `view.reveal` now has optional `endLine`/`endColumn` and a match is opened with its
  whole range selected (caret at the match end, so the test now expects "Ln 4, Col 13").

## Alternatives considered

- **Selecting the range now through `editor.action`:** that event carries only an action name; overloading it with
  positions would be a protocol change in disguise.

## References

- SPEC 5.7, 5.9 (`--line`); ADR 0170, 0502; ARCHITECTURE 6.6; Beads folio-y2u.6, folio-y2u.11
