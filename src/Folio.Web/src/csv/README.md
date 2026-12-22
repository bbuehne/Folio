# csv

The CSV/TSV table view (folio-7aq.17; ADR 0250 to 0253, 0863). Shown in the preview pane by `LivePreview` (`../render/preview.ts`) for
documents whose language is `csv` or `tsv`.

| File | Role |
|---|---|
| `parse.ts` | RFC 4180 parser with leniency, TSV without quoting, `;` sniffing, source lines per record. DOM-free. |
| `sort.ts` | Stable, numeric-aware, locale-aware column sort and the header click cycle. DOM-free. |
| `table.ts` | `TableRequest` / `TableResponse` / `TableBackend` and `TableBuilder` (parse cache, header, sort), and the limits on rows, columns and cells (`TableLimits`, `shownSize`, ADR 0863). Only what is shown is returned. DOM-free. |
| `tableWorker.ts`, `tableBackend.ts` | The dedicated worker (Vite `?worker`) and the page side that talks to it. |
| `tableView.ts`, `csv.css` | `TableView`: DOM built with `textContent` only, rows patched by index, sort buttons, header toggle, what is left out and the "Show more" buttons for rows and columns. Colours from the preview pane's `--folio-md-*` variables. |

`parse.ts`, `sort.ts` and `table.ts` run in the worker, so they import no DOM and are tested in the node Vitest project
(`tests/unit/csv/*.node.test.ts`).
