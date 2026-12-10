# 0370. CSV/TSV table: rows changed by a reload are highlighted by source line

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-2ep (deferred from ADR 0359, folio-e33.7).

## Context

ADR 0355 marks the Markdown blocks whose source lines share a line with the lines a reload changed, after the render of that version is patched in. SPEC 5.4 asks for the same in every rendered view. The table view (ADR 0250 to 0253) patches rows by index, but its worker response already carries the source lines of every shown row (`startLines`, `endLines`) and of the header record (`headerLines`), so no bridge or worker change is needed.

## Decision

- **Same pipeline.** `LivePreview.highlightChanged` already stores the pending change (docId, version, merged line runs). After a table render of exactly that version is applied, `#applyPendingTableHighlight` asks `TableView.rowsChangedBy(runs)` for the rows and marks them with `folio-changed` / `data-folio-changed`, using the same timer (`CHANGE_HIGHLIGHT_MS`, 1.8 s) and clear path as the Markdown blocks. A newer version drops the request; a hidden pane marks nothing (all unchanged from ADR 0355).
- **Identity is the source line, never the row index.** `src/csv/changedRows.ts` (pure, no DOM) intersects each row's `[startLine, endLine]` with the runs, using `intersectsLines` from ADR 0355. A quoted record spanning several lines is marked when any of its lines changed. With a view-only sort the shown order differs from file order, but the response's lines travel with each row, so the right rows are marked wherever they sort. Sorting or "Show more" while a mark is visible clears it (rows move under it).
- **Header row.** When "First row is header" is on and the header record's lines intersect a run, the whole header row is marked. It is a normal `tr`; the cells' own backgrounds are kept (sticky header stays opaque).
- **Rows not on the shown page** (beyond the 2,000-row cap) are not in the DOM; nothing is marked and nothing is remembered. The "Showing the first N of M rows" line is unchanged. Rejected: marking when shown later (the highlight is a 1.8 s "look now" signal, a mark applied minutes later would be misleading) and a "changed rows below" hint (UI not in scope; revisit if agents rewrite far below the page often).
- **Inserted and deleted rows follow the Markdown rule (ADR 0355):** inserted lines are part of the changed ranges, so inserted records are marked; an edit that begins at the end of a record also marks that record (the range starts on its line); a pure deletion marks the line the deleted text started on, i.e. the record that moved into that place (the neighbour below), or nothing when that line is past the end.
- **Look.** Table cells paint their own backgrounds, so the tint is an inset `box-shadow` on each cell of the row over them (`--folio-changed-tint`, light/dark; transparent in high contrast where a 1 px outline in `--folio-changed-bar` is used, and `Highlight` in forced colors). The first cell has a 3 px bar in `--folio-changed-bar`. The animation (`folio-changed-row-fade` / `-first`) fades the tint over 1.8 s like the Markdown blocks; under reduced motion (OS preference or `data-folio-reduced-motion`) the animation is `none` and the static tint is shown until removal at the same moment (ADR 0353).
- **Scroll.** The table DOM is patched in place, so the scroll position is untouched by the render; nothing scrolls to the marked rows (ADR 0357: the same text stays in view).

## Consequences

- No bridge, worker, Core or WPF change; `render.completed` timing is unchanged (marking happens before `#finish`, synchronously).
- Rows that moved because the edit inserted or removed records above them are marked only if their own lines intersect; their `data-source-*` and row numbers are updated by the patch.
- **Not verified:** the real WebView2 app (Chromium/Edge through Playwright against the fake host only); high-contrast and forced-colors painting beyond the CSS rules.
