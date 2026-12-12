# 0804. HTML files above the preview limit open in the raw view

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** folio-8gx.1 (M8 performance pass); amends ADR 0733

## Context

ADR 0733 opens files in `view.defaultMode` (default Rendered) except Markdown and CSV/TSV above
`largeFile.previewThresholdBytes`, whose preview would only show the size notice. HTML was exempt because its isolated
view (ADR 0400) has no size limit. Measured in Release (docs/PERFORMANCE.md): HTML of 1.1 MiB and 5.3 MiB rendered in
0.9 and 1.2 s, but a 55.8 MiB page took 21.5 s and left about 4.1 GB private in the WebView2 processes (Folio's own process
grew to 5.3 GB before ADR 0803). The same file opens raw in about 2 s.

## Decision

`OpenViewMode.ForOpenedFile` applies the preview limit to HTML as well: an HTML file whose UTF-8 size is above
`largeFile.previewThresholdBytes` (default 5 MiB) opens Raw. Choosing Rendered or Split afterwards still draws the page
(the isolated view itself is unchanged and shows no notice). Restored tabs keep their saved view, as before.

## Consequences

- One rule for every previewable format; the setting raises or lowers it for all of them.
- An HTML page just above 5 MiB that would render in about a second now opens raw; the user switches with Ctrl+2 (Rendered View) or
  the view buttons.
- The HTML view still reloads 700 ms after typing stops (ADR 0402) whatever the size; a size gate for those live reloads is
  not built (folio-8gx.9). Superseded by ADR 0805: automatic reloads above the limit pause with a notice.
