# views

Page-level views: Monaco raw editor, rendered preview, split mode and diff view, plus the CSV/TSV table view later.

Built so far: `viewLayout.ts` (Raw / Rendered / Split layout driven by `view.setMode`, ADR 0170, folio-7aq.13). `#folio-preview[data-folio-preview-root]` is the empty seam the Markdown preview (folio-7aq.4, folio-7aq.14) renders into. `#folio-diff` is the diff view's pane: while it is open it replaces the editor, splitter and preview panes in every mode (`setDiffOpen`); the view itself is `src/editor/diffView.ts` (folio-e33.6, ADR 0351).

Built by Beads tasks `folio-7aq.3` (Monaco raw editor), `folio-7aq.13` (view modes Raw/Rendered/Split), `folio-e33.6` (diff view) and `folio-7aq.17` (CSV/TSV table view).
