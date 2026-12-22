# 0252. Table view: parse in a worker, cap rows, reuse the preview's render state

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.17.

## Decision

**Seam.** `LivePreview` (ADR 0214, 0215) renders CSV and TSV through a second backend, `TableBackend`
(`src/csv/table.ts`), next to the Markdown `RenderBackend`. It reuses all of `LivePreview`'s machinery: coalesced renders
with at most one in flight, dropping results for a closed document, the `(docId, seq, version)` identity, the page
render state (`pending` until the pane shows the newest version) and `render.completed`. Only what is rendered differs:
`TableView` (`src/csv/tableView.ts`) owns a `div.folio-csv` in `#folio-preview` next to the Markdown `article`; one of the
two is hidden. A language change between Markdown and CSV switches them. Without a table backend (tests that do not pass
one) CSV keeps the "no preview for this file type" notice.

**Worker.** `src/csv/tableWorker.ts` (Vite `?worker`, same origin, CSP `worker-src 'self'`, created on first use) runs
`TableBuilder`: parse, per-column numeric detection, sort, cap. The request carries the text and the view options; the
response carries only the rows to show plus counts. Measured (Edge, `csv.spec.ts`, 2026-12-10): a 4.7 MB file with 60,000
rows renders its first 2,000 rows 50 to 80 ms after the open message (render.completed `durationMs`); in Node the
`TableBuilder` parses 4.6 MB / 100,000 rows in about 80 ms and sorts a column in about 30 ms. That would be a visible hitch
on the main thread at the largest size under the default threshold, so the worker stays (same reasoning as ADR 0213).

**Row cap.** At most 2,000 rows are rendered (DOM size, not parse time, is the limit: each row is 1 + N cells). A notice
below the table says "Showing the first 2,000 of 60,000 rows." with a "Show 2,000 more" button (limit per document, in
memory). The cap is applied after sorting. Rows are patched by index (`TableView.#syncBody`): an unchanged row keeps its
element, a changed one has only its changed cell texts updated, so typing in Split mode does not rebuild thousands of nodes
and the scroll position survives.

*(2026-12-22, folio-927.7: the number of columns and cells is limited too, see [ADR 0863](0863-the-table-view-limits-columns-and-cells.md).)*

**Size threshold.** `largeFile.previewThresholdBytes` (default 5 MiB, ADR 0215) applies to CSV and TSV exactly as to
Markdown: above it the pane shows the "Live preview is off" notice and nothing is parsed, so a 50 MB CSV never reaches the
worker (the check is O(1) for text that obviously exceeds the limit). Raising the threshold makes the worker parse larger
files; memory then grows with the row count (strings per cell), which is why the default is conservative. Not measured at
50 MB because of this guard; not measured above the default threshold at all.

**Render state with view options.** A header click, the header toggle and "Show more" change the render options without
a new document version. `LivePreview` marks the pane not current (`pending`), renders again and reports `render.completed`
again for the same version (the host and Folio.Snap wait for the next `complete`; a duplicate for the same version is
harmless). Each request remembers the options epoch it was made with; a result for an older epoch is applied (it is
newer than what is shown) but does not complete, and a render with the current options follows.

**Edits to shared files** (for the parallel folio-7aq.5): `render/preview.ts` gained the optional `tableBackend`, the
`InFlight.epoch` field, `#startTable` / `#onTableResult` / `#finish` (the common tail of both result paths), `#hasContent`,
`#kind`, and `#scrollMap` now queries `[data-source-start]` from the pane root instead of the Markdown article. The Markdown
paths are otherwise unchanged. `main.ts` creates the table backend and imports `csv.css`.

## Consequences

- Colours come from the preview pane's `--folio-md-*` variables (`preview.css`), so light, dark and high contrast follow
  `data-folio-theme` without new theme code (checked in Playwright).
- The table has a sticky header (`position: sticky` on the `th`s) and a source-line column.
- Not covered by automated tests: a visual check by eye of the dark and high-contrast table; keyboard operation of the
  header buttons beyond what the browser provides.

## Alternatives considered

- **Virtualized rows:** needs measured row heights (cells wrap, multi-line cells) and complicates scroll sync and find;
  a cap with "Show more" is honest and simple. Revisit if users want to scroll all of a large file.
- **Main-thread parse for small files:** two code paths for a gain of a few milliseconds.
- **Sorting in the page on the capped rows:** would sort only the visible rows, which is wrong.
