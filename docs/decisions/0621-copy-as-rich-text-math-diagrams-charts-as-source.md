# 0621. Copy as Rich Text: formulas, diagrams, charts and maps are copied as their source

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.3
- **Amended by:** the amendment below (folio-u6y.6, 2026-12-18, Accepted (revisit)): drawn, visible blocks are copied as
  pictures, with the source as alt text and in the plain text; every other block is still copied as its source.
- **Amended again by** the second amendment below (folio-5ct, 2026-12-19, Accepted (revisit), owner q58): every block of the
  selection is pictured, always in the light theme, the ones not visible on a light page drawn again on a hidden, off-screen
  capture surface.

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

## Second amendment: light pictures of every block, drawn on a hidden capture surface (folio-5ct, 2026-12-19, Accepted (revisit))

### Context

The first amendment pictured only blocks that were drawn and wholly visible, as rendered: a Select All over a long document
pictured the blocks on screen only, and a dark theme gave light-on-dark pictures. The owner chose (q58, option A) to render the
selected blocks on a hidden, off-screen capture surface with no visible change on screen, and to make every picture light,
whatever the app theme.

What WebView2 documents about drawing without being seen (Microsoft Learn, WebView2 reference 1.0.4370.26, checked through
Context7, and the browser-flags page):

- `CoreWebView2Controller.IsVisible = false`: "the WebView is transparent and is not rendered". A hidden controller (or a hidden
  parent window) therefore cannot be captured; there is no documented offscreen or windowless rendering mode for the HWND
  controller.
- `CoreWebView2.CapturePreviewAsync` "captures an image of what WebView is displaying"; nothing is said about occluded or
  off-screen windows.
- Chromium's native window occlusion is not a documented WebView2 switch (the flags page does not list it, and flags are "not
  for production"), so no browser argument is used.

No documented API renders a WebView2 that is not shown. What is documented is that a shown, visible controller renders. A window
can be shown (`WS_VISIBLE`) where no monitor displays it: that is the approach, with a check in every capture that the frame is
the one asked for, so a surface that does not draw (if Windows or Chromium treated the off-screen window as occluded) gives no
picture rather than a wrong one.

### Decision

- **Which blocks.** The host asks `clipboard.richSelection` with `pictures` and, when it has the surface, `offscreen`. The page
  lists every formula, diagram, chart or map of the selection (at most 64; later ones keep their source) with what the preview drew
  it from (`renderSource`: the TeX, or the fence text; `language`: the fence language) and the preview's text column at 100 %
  zoom (`contentWidth`). A block also gets its viewport rectangle only when it is drawn, wholly visible **and the page shows the
  light theme**; a dark or high-contrast page gives none (and holds no highlight).
- **Fast path, light only.** Blocks with a rectangle are cut from one `CapturePreviewAsync` of the editor page as before
  (folio-u6y.6). On a light page this is the same light picture the surface would draw (same renderers, same stylesheets);
  `clipboard.captureDone` follows. Every block still without a picture goes to the surface.
- **The surface (shell, `WebViewCaptureView`).** A WebView2 controller of the app environment (same browser process, same
  WebView2 thread) parented to a window of its own:
  - `WS_POPUP`, created without `WS_VISIBLE`, extended styles `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`: never in
    the taskbar or Alt+Tab, never activated, not even by a click, mouse input passes through;
  - placed 2000 device pixels left of the virtual screen (the union of all monitors), and checked with
    `MonitorFromRect(MONITOR_DEFAULTTONULL)` after creation, after every resize and before every capture; when a monitor could
    show it (a display added on that side), it is moved again, and if it still touches one the capture is refused and the block
    keeps its source;
  - only then shown with `SW_SHOWNOACTIVATE`; moved and sized only with `SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOOWNERZORDER`;
    the controller is never given focus (a `GotFocus` is logged as a fault).
  - The page is `capture.html`: the app pages' lockdown (no navigation off the app origin, every other request answered 403, no
    dev tools, context menus or browser keys in any build), a stricter CSP than the editor (images only from the app, `data:` and
    `blob:`; no remote content, no document folder), no bridge (web messages from the app origin only, checked like the bridge's),
    and it never loads user HTML. Charts that read data files cannot read them here and keep their source.
- **Rendering (web, `src/capture/`).** The page always shows the light theme. Each block is written back as the Markdown it came
  from by the Markdown module's own serializer (fences long enough, dollars as the math syntax needs) and rendered by the
  preview's own pipeline: render worker and sanitizer, KaTeX with its fonts, Mermaid, Vega and maps with their scoped
  sanitizers, at the editor's text column width. Blocks pair with what was drawn by order and kind (and inline or display for
  math); if the counts differ, no block of that copy is offered, so a picture can never stand for the wrong block.
- **Capture.** Per block the page scrolls it to the top left, paints an 8 x 8 CSS-pixel marker square in the top-left corner in
  a colour for this step (a palette of 8 saturated colours, consecutive steps differ, steps run on across copies), waits two
  frames and reports the box and viewport. The host captures (`CapturePreviewAsync`), reads the marker pixel and cuts the box
  (`PreviewBlockPictures.CutShot`) only when the marker shows this step's colour (each channel within 40); otherwise the frame
  is stale or blank and the block keeps its source. The page draws at 100 %: the CSS box is the paste size.
- **Lifecycle (`BlockCaptureSurface`).** Created on the first copy that needs it (no WebView before), one copy at a time, closed
  after 60 s without a copy, closed at once when it fails (made again by the next copy), closed with the editor service.
- **Caps and time.** The first amendment's caps stay (per picture and per copy, 64 blocks). The window is at most 4096 device
  pixels on a side; a block larger than that is not wholly in the capture and keeps its source. Each copy has 10 s on the surface,
  the surface's creation included; blocks the time does not reach keep their source, logged. The capture page bounds its own
  render at 15 s so a stuck render never holds its queue.
- **Theme: always light.** This replaces the first amendment's "captured as rendered".

### Consequences

- A Select All over a long document pastes every formula, diagram, chart and map as a light picture, without anything moving,
  flashing or taking focus on screen, when the surface draws.
- If the off-screen window does not draw on some machine (not documented either way; see Not verified), the marker check turns
  every surface picture into the source: off-screen and dark-theme blocks then paste as their source, as before this amendment,
  and visible blocks of a light page are still pictured by the fast path.
- A user stylesheet (`preview.css`) is not applied on the surface; the fast path does apply it. Charts with data files and
  remote images inside diagrams keep their source.
- The first copy that needs the surface takes longer (a controller and the page load, typically well under the 10 s).

### Alternatives rejected

- `IsVisible = false`, a hidden or minimized window, `TrySuspend`: documented not to render.
- Scroll each block into view in the editor page and back, or re-theme it there: visible (the owner's rule).
- DevTools `Page.captureScreenshot` with `captureBeyondViewport` on the editor page: resizes the visible page for the capture.
  On the hidden surface it would avoid scrolling, but `captureBeyondViewport` and `fromSurface` are experimental protocol fields;
  the documented `CapturePreviewAsync` with the marker check is used instead.
- A layered window with zero alpha, DWM cloaking: invisibility by composition tricks whose effect on Chromium's drawing is no
  better documented than an off-screen position, and a wrong alpha would flash on screen. Off-screen placement cannot show
  anything on a monitor whatever the drawing does.
- Composition hosting (`CoreWebView2CompositionController`) into an offscreen visual: still needs a window, more code, no
  documented gain for capture.
- Command-line flags against occlusion (`--disable-features=...`): undocumented for WebView2 and would apply to every editor of
  the shared browser process.

### Platforms

- **Logic:** which blocks and their render input (web `blockPictures.ts`, `richCopy.ts`); the capture page's rendering, pairing
  and marker (`src/capture/`, standard DOM); the protocol, marker test and the driver (`CaptureSurfaceMessages`, `CaptureMarker`,
  `CaptureSurfaceDriver` in Core); the clipboard forms (`RichClipboard`, `BlockPicture` with its own paste size). The shell only
  hosts the view, keeps its window off screen and cuts pixels (`WebViewCaptureView`, `BlockCaptureSurface`,
  `CaptureWindowGeometry`, `PreviewBlockPictures.CutShot`).
- **Platform services:** `IBlockRenderSurface` (ViewModels) and `ICaptureSurfaceView` (Core). Windows: WebView2 in an off-screen,
  never-activated popup, `CapturePreviewAsync`, WPF imaging.
- **macOS:** an offscreen `WKWebView` (not in any window, or in a borderless `NSWindow` outside every `NSScreen` frame) loading the
  same capture page, and `WKWebView.takeSnapshot(with:completionHandler:)` with a `WKSnapshotConfiguration` whose `rect` is the
  block's box (`afterScreenUpdates` true); the marker check stays as the guard against a snapshot of an undrawn view. Same
  messages through `WKScriptMessageHandler` / `evaluateJavaScript`.
- **iOS companion (iPhone, iPad):** the same offscreen `WKWebView` + `takeSnapshot`, if the companion offers Copy as Rich Text.
- **Linux (later):** WebKitGTK `webkit_web_view_get_snapshot` on an offscreen `WebKitWebView` (not checked).
- **Data and protocol:** OS-neutral. Bridge additions are optional (`offscreen`; `renderSource`, `language`, optional rectangle and
  paste size; `contentWidth`), so an older host gets the first amendment's behaviour (light pages only) and an older page lists
  visible blocks only. The capture page's messages are JSON with no platform data.

### Not verified

- **That an off-screen, shown WebView2 window draws.** Not run on this machine (the task's machine-load rule forbids window tests
  and starting Folio). The design does not depend on it for safety: a surface that does not draw gives no pictures (the marker
  check), never a visible window or a wrong picture. It needs a CI or owner run (`RichClipboardPasteTests` style window test, or
  Select All + Copy as Rich Text in a dark theme and pasting into WordPad).
- That nothing takes focus or activation when the controller is created in a `WS_EX_NOACTIVATE` window on the shared WebView2
  thread (documented styles; a `GotFocus` is logged if it happens).
- Mermaid, Vega and map pictures from the surface against the preview's own drawing by eye; pasting into Word and Outlook
  (folio-u6y.7).
