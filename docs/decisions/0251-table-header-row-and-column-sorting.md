# 0251. Table view: first row is the header (toggle), sorting is a stable, numeric-aware view operation

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.17.

## Decision

**Header row.** The first record is the header by default; a "First row is header" checkbox above the table turns that off
(columns are then named A, B, C like a spreadsheet and the first record is data). A blank header cell, or a column beyond
the header's width, is also named by its letter. No auto-detection: guessing wrongly is worse than one click, and agents
that write CSV almost always write a header.

**Sorting is a view operation.** A click on a column header cycles ascending, descending, unsorted; a click on another
column starts ascending. The header is a `<button>` inside `<th aria-sort>` (keyboard and screen reader friendly). Sorting
only reorders what the table shows: it sends no edit, never touches the Monaco model or the file, and is not part of
`doc.changed`. The summary line says "sorted (view only; the file is not changed)" while a sort is active.

**Order.**

- A column is numeric when every non-blank cell is a plain decimal number (optional sign, fraction, exponent; no thousands
  separators, currency or percent). Numeric columns sort by value and are right-aligned.
- Any other column, including one that mixes numbers and text, sorts as text with `Intl.Collator` (locale-aware, natural
  numeric order: `item2` before `item10`). Deciding per column keeps the order a true total order; a cell-by-cell "numbers
  before text" rule is not transitive for mixed content.
- Blank cells sort last in both directions. The sort is stable; ties keep their source order, also when descending.

**View options** (header toggle, sort, row limit) are kept per document id in page memory. They are not persisted in the
session and are lost on a page reload (revisit if the owner wants them remembered; the session already stores the view mode).

**Cells are text.** Every cell is set with `textContent`; HTML in a cell is shown as text (tested in Vitest, Playwright
and the in-process WebView2 test).

## Consequences

- A sort re-asks the worker with the new options. The worker caches the last parse (keyed by the text), so a sort of a
  4.7 MB file costs the sort, not another parse (measured in ADR 0252).
- The sort is applied before the row cap (ADR 0252): "sort by score descending" shows the real top rows of the whole file.
- While a sort is active the rows are not in source order, so scroll sync is off (ADR 0253).

## Alternatives considered

- **Cell-wise mixed comparison** (numbers before text): not a total order for mixed columns.
- **Sorting in the editor** (rewriting the file): violates "the app never alters a user file except on explicit save".
- **Header auto-detection:** heuristic with visible failure modes; the toggle is explicit.
