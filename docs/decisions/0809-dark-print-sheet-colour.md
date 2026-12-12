# 0809. A dark document prints one colour edge to edge: `@page { background }`, not margin-to-padding

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-eat
- **Amends:** [ADR 0610](0610-print-and-pdf-settings-stylesheet-and-scope.md) (page margins stay the host's)

## Context

A PDF made with `print.theme` "document" from a dark page had a margin band darker (#121212) than the page (#1e1e1e).
Cause, reproduced with Edge's PDF printing (the engine of WebView2 `PrintToPdf`): the root's background (`html { background }`
in export.css) is painted only inside the page box, i.e. inside the margins. The margin area is painted by the browser with
the canvas colour of the document's `color-scheme`, which is dark (#121212) for a dark export. The content streams show two
fills per sheet: the whole sheet in #121212, then the area inside the margins in #1e1e1e.

## Decision

- For a dark or high-contrast file, `buildExportDocument` (document.ts) adds `<style>@page { background: <theme --folio-md-bg> }</style>`
  after the stylesheet: #1e1e1e (dark), #000000 (high contrast). Chromium paints `@page` backgrounds over the whole sheet,
  margins included, and the area inside the margins keeps its own fill of the same colour, so every sheet is one colour.
  The light theme gets no rule, so light printing is byte-for-byte what it was.
- The margins are **not** moved into body padding with `@page { margin: 0 }`. The host sets them (PrintSettings margins,
  the print dialog), users' choices must keep working, and padding does not repeat on every page of a multi-page body.
- The rule is written by the document builder, not export.css, because `@page` cannot select on `html[data-folio-theme]` or
  read the page's custom properties. The colour values are duplicated from preview.css (a comment in each names the other).
- An HTML export made in a dark theme carries the rule too: printing it from a browser gives the same sheet.

## Consequences

- `tests/e2e/exportPrintPage.spec.ts` prints the export to a PDF in Edge and reads the filled rectangles from the content
  streams: dark has the sheet fill equal to the page colour on every page and the page colour reaching the bottom margin;
  a control run without the rule shows #121212 (the bug); light has no non-white fill and no `@page`.
- Not verified here: WebView2's runtime may be a different Chromium build than Edge on the test machine; `@page { background }`
  has been supported in Chromium for a long time, but the real `PrintToPdf` path is covered only by ExportPdfTests (to run).
