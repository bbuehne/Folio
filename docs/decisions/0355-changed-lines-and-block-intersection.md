# 0355. Changed lines from the applied ranges; rendered blocks marked by source-line intersection after the render of that version

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.7. Builds on ADR 0214 (keyed block patching), 0217.

## Decision

- **Which lines changed.** `doc.applyEdits` returns, through `TextModelPort.applyEdits`, the ranges the inserted text occupies *after* the edit (the inverse operations of
  `pushEditOperations`). `changedLineRanges(ranges, lineCount)` (`src/editor/changedRegions.ts`, pure, tested) turns them into sorted, merged, clamped `{start,end}` line runs.
  A range ending at column 1 of a later line did not touch that last line; an empty range (a deletion) marks the line it was removed at. The ranges and the resulting
  decorations were checked in Chromium against real Monaco 0.58.0 for a two-edit batch with a replaced and an added line, and for a pure deletion (e2e `reload.spec.ts`).
- **One computation, two views.** The session computes the runs once and gives them to the preview through the optional observer method `DocumentObserver.highlighted(doc, lineRanges)`,
  called after `changed` for the new version.
- **Rendered view uses the keyed patch result.** `LivePreview.highlightChanged` stores `{docId, version, lineRanges}`. When the render of exactly that version has been patched in
  (`#onResult`, after scroll restore), the top-level blocks (`#mounted`) whose `data-source-start..end` share a line with a run get the mark. Unchanged blocks keep their DOM (the keyed
  patch reuses them) and are not marked unless the change touches their lines. A block whose key is new is by construction a changed block, but the mark is driven by the line
  intersection, not by "was created", so a block that moved without changing is not flagged and an identical duplicate that sits on a changed line is.
- **Dropped when stale.** If the pane renders a later version first (the user typed meanwhile) the request is dropped: its line numbers describe old text. A hidden pane (Raw
  mode) stores nothing, since its next render is not the reload's. A render error or the `MissingBlockError` full-render fallback clears it.
- **Limits, stated honestly.** A deletion between two blocks (on a blank line) marks nothing in the rendered view; the raw view still marks the line. CSV/TSV tables are not highlighted (ADR 0359).
  Async blocks (charts, diagrams) are marked as whole blocks when their source lines changed, before their content finishes drawing.

## Consequences

`PatchStats` is unchanged. If the patcher ever returns the set of created blocks, it could be combined with the line test to cut false positives.
