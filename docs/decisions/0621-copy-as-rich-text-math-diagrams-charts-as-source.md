# 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.3

## Context

The preview draws math with KaTeX (HTML plus web fonts) and Mermaid, Vega-Lite and map blocks as inline SVG. Pasted as
HTML, KaTeX markup needs its stylesheet and fonts and comes out as scrambled text in Word and Outlook; inline SVG is
dropped or misdrawn by most mail and word processors, and RTF cannot hold it. Rasterizing in the page is not reliable:
KaTeX inside an SVG `foreignObject` taints the canvas, and drawing SVG with external fonts to a canvas loses them.

## Decision

- Inline math becomes `<code>$tex$</code>`; display math `<pre><code>$$`, the TeX, `$$</code></pre>`. A selection that
  touches part of a formula copies the whole formula.
- Mermaid, Vega/Vega-Lite and map (GeoJSON/TopoJSON) blocks become `<pre><code>` with their source, as written in the
  document. A block that failed to render copies its source the same way.
- RTF and plain text carry the same source (code font in RTF).
- Nothing from KaTeX or the SVG output reaches the clipboard; SVG and MathML anywhere in the selection are removed.

## Consequences

- The paste is honest and editable (the source is what the author wrote), never broken markup.
- The pasted document loses the drawing. Pictures are the follow-up folio-u6y.6: render each block to PNG on the host
  (for example WebView2 `CapturePreview` of the block's bounds) and put it in HTML and RTF with the source as alt text.

## Alternatives rejected

- KaTeX HTML with inline styles: unreadable without its fonts.
- MathML: Word converts it on paste from some sources, Outlook and RichTextBox do not; it would need a second writer.
- In-page rasterizing: tainted canvas and missing fonts (above).
