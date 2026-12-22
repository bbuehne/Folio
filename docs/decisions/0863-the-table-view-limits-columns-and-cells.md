# 0863. The CSV/TSV table view limits columns and cells, not only rows

- **Status:** Accepted (revisit)
- **Date:** 2026-12-22
- **Task:** folio-927.7
- **Builds on:** [ADR 0251](0251-table-header-row-and-column-sorting.md), [ADR 0252](0252-table-worker-row-cap-and-render-state.md)

## Context

The table shows 2,000 rows and offers more (ADR 0252), but a row could have any number of fields. Every row gets one element per
column of the widest row, so one line with very many separators (a broken file, a file that is not a table) asked for that many
elements in every row. The worker's check for numeric columns also looked at every row for every column.

## Decision

**Three limits**, applied together after sorting (`shownSize` in `csv/table.ts`):

| | At first | Each "Show more" |
|---|---|---|
| Rows | 2,000 (as before) | 2,000 |
| Columns | 1,000 | 1,000 |
| Cells (rows times columns, empty ones too) | 200,000 | 200,000 |

- 200,000 cells is what 2,000 rows of 100 columns had before, so tables of up to 100 columns look and work as they did.
- A table of some hundreds of columns shows **all its columns**; it starts with fewer rows (400 columns: 500 rows).
- At least one row is always shown.

**Nothing is hidden without saying so.** The line above the table gives the real size and the part shown ("3 rows, 1,000,000
columns, showing the first 1,000 columns"), with a "Show 1,000 more columns" button beside it. The line under the table says how
many rows are shown, as before. "Show more columns" raises the cell limit too, so the rows on screen stay. The choice is kept per
document while the tab lives, like the row limit.

**The worker cuts too.** `TableBuilder` returns only the shown columns of the header, the rows and the numeric flags, so that is
all that crosses to the page. It looks only at fields that exist (`numericColumns`), so its work grows with the size of the text.
Sorting uses all rows and any shown column.

**Copy, Select All and find** work on what the table shows, as they did with the row limit. Export to HTML and the Explorer
preview pane handle Markdown only and never show this table.

## Consequences

- One broken line makes the whole table 1,000 columns wide and start with 200 rows. The summary shows the reason (the number of
  columns, "rows have different numbers of fields").
- To sort by a column beyond the limit, show more columns first.
- The length of one cell's text is not limited. The preview's size limit (5 MiB by default) bounds it.

## Platforms

- **Logic:** `src/csv/` in the web layer; the limits are DOM-free.
- **Platform services:** none.
- **macOS:** same.
- **iOS companion:** same code; it may want smaller first values (one constant).
- **Data and protocol:** nothing stored, no bridge change.
- **Web layer:** plain DOM.
- **Linux (later):** same.

## Alternatives considered

- **A column limit alone:** 2,000 rows of 1,000 columns are still two million elements.
- **Leaving out the element of a missing field:** the table would lose its grid lines, and a full wide table would gain nothing.
- **Only as many columns as an ordinary row has:** guesses which row is wrong, and hides the wide row's data more.
- **Drawing only what is on screen:** see ADR 0252.
