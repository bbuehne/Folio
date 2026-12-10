# 0253. Table view: scroll sync by source line, off while sorted

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.17.

## Decision

The table reuses the Split-mode scroll sync of ADR 0217 unchanged (`ScrollSync`, `ScrollMap`). Every body row carries
`data-source-start` and `data-source-end`: the 1-based source lines the record starts and ends on, from the parser (a quoted
multi-line field makes a record span lines; blank lines between records are skipped but still counted). The scroll map
therefore maps the editor's fractional top line onto the table position and back, in both directions, with the existing
loop suppression.

**What is supported**

- Editor top line to table row and back, with blank lines and multi-line records mapped over the space between neighbours.
- The editor's end and the table's end map to each other.
- The pane keeps its place across live updates (rows are patched in place) and across reloads of the same document (the
  top source line is kept in `sessionStorage`, as for Markdown).

**What is not**

- **While a sort is active, sync is off** (rows are not in source order, so a line has no single position). The sync
  returns when the sort is cleared. The top line is not saved while sorted.
- **Header row:** it carries no `data-source-*` attributes. It is `position: sticky`, so its box moves with the scroll
  position and would corrupt the map; line 1 maps onto the stretch above the first body row instead.
- **Rows beyond the cap** (ADR 0252) are not in the DOM; their lines map to the end of the table (the "Show more" notice).
- The source-line column shows the line each row starts on, so a row's position in the file is visible even when sorted.

## Verification

Playwright (`csv.spec.ts`): editor to table lands within 3 lines (editor line 107, table row line 107) and table to editor
within 3 lines (327 and 327) on a 1,500-row file; with a sort active, scrolling the table leaves the editor where it was.
Vitest covers the line mapping (`parse.node.test.ts`, `table.node.test.ts`).
