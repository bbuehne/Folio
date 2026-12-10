# 0357. `keepScroll`: the same text stays in view and the carets stay on their text; no pixel or selection restore

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.7. Supersedes the `keepScroll` handling of ADR 0131 in `EditorSession.applyEdits`. Rendered view: ADR 0217.

## Context

`applyEdits` with `keepScroll` used to read the selections and scrollTop before the edit and put them back after it. Measured in the built page against Monaco 0.58.0
(`tests/e2e/reload.spec.ts`, which failed against the old code): when an edit adds three lines above the viewport, restoring the old pixel `scrollTop` shows text three lines earlier than before
(the first visible line stays 101 while the text that was there moved to 104), and restoring the old selections puts the caret on a different line of text than it was on.
Without any restore (`keepScroll: false`) Monaco does keep the carets on their text by itself (a caret on line 105 went to 108) and keeps `scrollTop` unchanged in pixels, so the
view shows other text there as well.

## Decision

- Selections are not restored; Monaco's tracking moves them with the text.
- Scroll is placed so that the same text stays where it was: `mapLineThroughEdits(firstVisibleLine, edits)` (pure, tested) says where the old first visible line went (lines below an edit move
  by the lines it added or removed, `\r\n`, `\r` and `\n` each count once; a line an edit replaced collapses onto the first line of that edit). If the line moved, the page calls
  `EditorPort.scrollToLine(line, offsetPx)`, where `offsetPx` is how far the old view was scrolled past that line's top (`ViewSnapshot.firstVisibleOffset`); the offset is dropped when the line itself was replaced. Nothing is done when the first
  visible line did not move, when the view is at the top (`scrollTop` 0), or when `keepScroll` is false.
- Edits below the viewport change nothing (tested: first visible line, `scrollTop` within 2 px, caret line).
- **Rendered view**: ADR 0217's anchor capture and restore around `patchBlocks` already keeps the top block and its offset; verified for a reload above and below the viewport
  (`reload.spec.ts`: top block text unchanged, offset within 2 px). In Split mode the sync owns the preview position after an editor scroll, as before.

## Consequences

- The unit test "keeps the selection and scroll when asked" asserted the old restore; it was replaced (not weakened) by three tests of the new rule, with the reason in a comment.
- A caret inside text an edit replaced goes where Monaco puts it (the edits use `forceMoveMarkers`); not changed here.
- Verified in Chromium only; WebView2 uses the same Monaco and engine but has not been run for this.
