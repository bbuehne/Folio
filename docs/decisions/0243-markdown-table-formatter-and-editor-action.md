# 0243. Markdown table formatter and the editor.action event

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.15.

## Decision

- `planFormatTable` (`src/markdown/table.ts`) reformats the GFM table at the caret as one edit: outer pipes, cells padded, the delimiter row rewritten to fill
  each column (at least 3 wide) keeping alignment colons, header indentation kept, short rows padded, extra empty cells dropped, extra non-empty cells widen the table.
  The caret stays in the same cell at the same offset. A table ends at the first line without an unescaped pipe.
- **Width rule:** wide, fullwidth and CJK characters count 2 columns; emoji count 2 (a ZWJ sequence or flag is one emoji); combining marks, ZWJ and variation
  selectors count 0. This is monospace-editor width, not proportional rendering width.
- Palette command `markdown.formatTable` ("Format Markdown Table", category Markdown, no default gesture), enabled for a writable Markdown tab that shows the editor.
  It calls `DocumentTabViewModel.RequestEditorAction`; `BridgeSession` sends the host-to-page event `editor.action {docId, action:"formatTable"}`; the page
  edits like a user and the change returns as `doc.changed`.
