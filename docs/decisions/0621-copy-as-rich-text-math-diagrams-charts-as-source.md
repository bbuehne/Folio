# 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.3
- **Amended by:** the amendment below (folio-u6y.6, 2026-12-18, Accepted (revisit)): drawn, visible blocks are copied as
  pictures, with the source as alt text and in the plain text; every other block is still copied as its source.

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

## Amendment: pictures of drawn, visible blocks (folio-u6y.6, 2026-12-18, Accepted (revisit))

### Context

Copied as source, a formula or diagram is honest but loses its drawing. The page still cannot draw one into a PNG itself (the
reasons above), so the picture must come from the browser's own rendering. WebView2 offers `CoreWebView2.CapturePreviewAsync`
("captures an image of what WebView is displaying": the visible page, PNG; Microsoft Learn, WebView2 reference, checked through
Context7) and, through `CallDevToolsProtocolMethodAsync`, DevTools `Page.captureScreenshot` with a clip and
`captureBeyondViewport`. The preview scrolls inside its own pane (`.folio-pane-preview { overflow: auto }`), so a block outside
the pane is clipped by the pane, not by the viewport: `captureBeyondViewport` would not reach it, and it resizes the page's
layout for the capture.

### Decision

- **Which blocks.** When the host can capture (`IPreviewPictureSource`; the WPF `EditorWebView`), it asks
  `clipboard.richSelection` with `pictures: true`. The page lists each formula, diagram, chart or map of the selection that is
  drawn (`data-folio-block-state="done"`, not an error box) and **wholly visible**: inside the window, inside every clipping
  ancestor (the preview pane, a wide chart's own scroller), not covered by anything else (sampled with `elementFromPoint` at
  the centre and near the corners), and, for inline math, on one line. Its box is a formula's glyphs (`.katex-html` and what
  is in it, plus 1 px inline or 4 px display margin), not the full-width line of a display formula; a diagram's `svg` or
  `canvas`. Every other block (scrolled out, partly visible, covered, pending, failed, beyond the 64th) is copied as its
  source exactly as before, with a line in the log.
- **No visible change.** Nothing is scrolled, resized, activated or re-themed to capture more. The only change on screen is
  that the pictured blocks' selection highlight and focus ring are hidden (`data-folio-capturing`, clipboard.css) from just
  before they are measured until `clipboard.captureDone` (sent by the host after the capture, whatever its outcome) or 5 s.
  The page waits two animation frames (at most 100 ms) after hiding the highlight before it measures and answers.
- **Capture and cut (shell).** One `CapturePreviewAsync` of the editor page. The page's boxes are CSS pixels of its viewport;
  the shell scales them by the capture's own size over the viewport's (`innerWidth`/`innerHeight` sent with the answer), so
  the display scale, the WebView zoom and the content zoom need no knowing. A capture whose horizontal and vertical scales
  differ by more than 3 % (the window changed size in between) gives no pictures. Edges are rounded outwards; a box more than
  one pixel outside the capture gives none.
- **Caps** (`BlockPictureLimits`): one picture at most 4096 px on its long side and 8 megapixels (scaled down, never up), and
  at most 2,000,000 bytes as PNG (scaled down again by the byte ratio up to 3 times, then left out); all pictures of one copy
  at most 6,000,000 PNG bytes (later ones keep their source). The clipboard holds each picture twice (base64 in the HTML, hex
  in the RTF), so pictures add at most about 20 MB to a copy.
- **On the clipboard** (Core `RichClipboard`): in the HTML `<img src="data:image/png;base64,..." alt="<source>">` at the
  page's size at 100 % content zoom (inline math with `vertical-align:middle`, display blocks in their own `div`); in the RTF
  a `\pict\pngblip` group with `\picwgoal`/`\pichgoal` from the same size (15 twips per CSS pixel, at most 6.5 in wide); the
  plain text keeps the source. A block without a usable picture (none, not a PNG, over a cap) gets the source as code in both
  forms, written by the host in the page's code style. Tokens (`folio-block-picture-<nonce>-<n>`) are checked like image
  tokens: malformed, repeated or unlisted ones become alt text and never reach the clipboard.
- **Theme: captured as rendered.** In a dark theme the pictures are light-on-dark. Re-rendering the blocks in the light
  theme for the capture would flash them on screen (the rule above); an offscreen light rendering is left to a follow-up if
  owners want it. Recorded here so a dark paste is not taken for a bug.
- This amends ADR 0622's "no `data:` URLs in the HTML" for these pictures only: there is no file to link, and the cap
  bounds the size. Document images are unchanged.

### Consequences

- A formula or diagram the user can see pastes as what they saw; one off screen still pastes as its source (scroll it into
  view and copy again for a picture). Select All over a long document therefore pictures only the blocks on screen.
- `text/plain` and the alt text keep the source, so nothing is lost when a program drops pictures.
- The selection highlight on pictured blocks disappears for the length of the capture (typically well under a second).

### Alternatives rejected

- DevTools `Page.captureScreenshot` with `captureBeyondViewport`: cannot reach content clipped by the preview's own scroller,
  and relayouts the page at a different viewport size during the capture.
- Scrolling each off-screen block into view, capturing and scrolling back: visible jumps.
- Rasterizing in the page or in a hidden second WebView: the reasons above, and a second rendering that can differ from
  what the user saw.

### Platforms

- **Logic:** which blocks and their boxes in the web layer (`blockPictures.ts`); the arithmetic, caps, token checks and both
  clipboard forms in Core (`BlockPictureLimits`, `RichClipboard`); the shell only captures and cuts pixels
  (`PreviewBlockPictures`, WPF imaging).
- **Platform services:** a capture of the web view behind `IPreviewPictureSource` (ViewModels); Windows: WebView2
  `CapturePreviewAsync`, cut and encoded with WPF `CroppedBitmap`/`PngBitmapEncoder`.
- **macOS:** `WKWebView.takeSnapshot(with:completionHandler:)` with a `WKSnapshotConfiguration` whose `rect` (view
  coordinates, which must lie within the web view's bounds; Apple WebKit documentation, checked through Context7) can be each
  block's box directly, or one snapshot of the bounds cut as here; `afterScreenUpdates` replaces the page's two-frame wait.
  The clipboard forms are the same bytes (`NSPasteboard` HTML and RTF).
- **iOS companion (iPhone, iPad):** same `takeSnapshot` API if the companion offers Copy as Rich Text; desktop only for now.
- **Data and protocol:** OS-neutral; bridge additions are optional fields and one event (`pictures`, `blocks`,
  `viewportWidth`/`viewportHeight`, `clipboard.captureDone`), so older hosts and pages keep working with sources only.
- **Web layer:** standard DOM only (`getBoundingClientRect`, `elementFromPoint`, `::selection`); works in WKWebView.
- **Linux (later):** WebKitGTK `webkit_web_view_get_snapshot` (visible region) would serve the same seam; not checked.

### Not verified

- Pasting into Word, Outlook and WordPad (the manual check of folio-u6y.7). The RichTextBox paste test with pictures
  (`RichClipboardPasteTests.A_rich_text_box_pastes_a_formula_and_a_diagram_as_pictures`) is written for CI and owner runs; it
  was not run on the development machine (it replaces the real clipboard).
- A real `CapturePreviewAsync` cut against a live page (window tests were not run here). The cut is tested on a fake capture;
  the page's boxes are tested in Edge with real KaTeX layout (Playwright) and with stubbed layout (Vitest).
- Mermaid, Vega and map boxes in real layout (the Playwright test covers formulas only).
