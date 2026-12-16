# 0203. PDF view: pdf.js in the user-content WebView2, a narrow message channel, consent before the first download

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16
- **Task:** folio-7kw.4 (PDF rendered view and error panel)

## Context

ADR 0201 (owner, q36) chose pdf.js over the WebView2 built-in PDF viewer for the rendered view of LaTeX documents, so the reading
position survives an agent's rebuild, SyncTeX can work both ways, and Folio's theme and find apply. It left three things to this
task: the exact pdf.js version, where pdf.js runs, and its security settings. The orchestrator fixed the security stance: **the
compiled PDF is user content**, so pdf.js must not run in a page that has the Folio bridge (SPEC 3.4: the bridge is for app pages
only), and its only link to the host is a narrow, validated channel for the reading position, zoom, a click position (SyncTeX,
folio-7kw.5) and find. SPEC 5.5 and ADR 0013 also need the first Tectonic download to be visible and to fail clearly; the owner's
brief adds that it must be asked for first.

## Decision

**Version.** `pdfjs-dist` **6.5.438** (Apache-2.0, newest stable on 2026-12-16), pinned exactly. It contains the fixes for
CVE-2024-4367 (arbitrary JavaScript from a crafted font, fixed in 4.2.67) and CVE-2026-16633 (GHSA-hq66-cqwq-w95j, arbitrary
JavaScript on opening a malicious PDF, fixed in 6.2.108), the GitHub advisories for the package on that date. Bundled locally
(offline rule): its own Vite build (`vite.pdfview.config.ts`) into `web\pdfview\`, which fails if anything but pdfjs-dist is
bundled. Shipped too: the wasm image decoders (OpenJPEG, JBIG2/CCITT, qcms) with their licenses. Not shipped: the PDF scripting
sandbox and QuickJS, the CMaps and ICC profiles, and the standard fonts (the Liberation fonts there are GPL-2.0 with a font
exception, outside the license rule; pdf.js falls back to system fonts, and Tectonic embeds every font it uses).

**Where it runs.** In a WebView2 of the **user-content environment** (ADR 0400: its own user data folder, browser process,
WebView2 thread, and the Chromium arguments of ADR 0820 that leave Chromium no network of its own), like the isolated HTML view,
but on an origin of its own, `https://pdf.folio.invalid/`. The page is Folio's (`pdf-viewer.html`, `src/pdfview/`), the PDF is
data. Every request goes through the view's request filter (`PdfViewHosting`, Core, unit tested): files of `web\pdfview` only (no
dot segments, escapes, backslashes or colons; `.html .js .mjs .css .svg .wasm` only; the resolved path must stay inside the folder),
and `/document/<n>.pdf`, the PDF of revision n from memory, newest revision only. Everything else is 403, including the app pages'
origin. The app pages cannot load pdf.js either: ESLint forbids `pdfjs-dist` outside `src/pdfview`, and `src/pdfview` may import
nothing of the bridge, Monaco or the renderers.

**Settings.** As an isolated HTML view (`UserContentLockdown`: no host objects, no dev tools, no browser accelerator keys, no
autofill, reduced context menu, permissions denied, downloads, popups, frames, dialogs and external schemes refused) with two
differences: scripts on (they are Folio's: pdf.js) and **web messages on** (the channel). Browser zoom is off; the page scales the
PDF itself. pdf.js options: no scripting manager, `enableXfa: false`, `annotationMode: ENABLE` (links and non-form annotations; no
form fields, no annotation storage), the annotation editor disabled, `enablePermissions: false`. `isEvalSupported` no longer exists
in pdf.js 6 (the font path that compiled code was removed); instead the page's CSP has no `'unsafe-eval'` (`script-src 'self'`,
`connect-src 'self'`, `default-src 'none'`, no frames, objects or forms), sent as a header by the host and repeated in a meta tag.
The worker's own CSP adds only `'wasm-unsafe-eval'` (WebAssembly for the image decoders, not JavaScript eval).

**The channel (protocol v1).** WebView2's plain web messages, flat JSON objects with `v: 1` and `type`; unknown types, unknown or
missing fields, wrong kinds and out-of-range numbers are refused whole, on both sides (`src/pdfview/protocol.ts` and
`PdfViewChannel`, the same rules, both unit tested). The host also checks the message's source is the page's origin, and caps its
length. Host to page: `open {revision, restore, zoom, theme}`, `clear {theme, note}` (no PDF: the page draws `note`, at most 300 characters, as text in the theme; amended 2026-12-16, folio-06s.5, because a WPF overlay where the page's window is can never be seen), `zoom`, `theme`, `find {op, query, matchCase, wholeWord}`.
The page names no URL: it loads `document/<revision>.pdf` relative to itself. Page to host: `ready`, `opened {revision,
pageCount}`, `failed {revision, reason}` (a fixed set: invalid, missing, password, unexpected; never text from the PDF),
`position {revision, page, top, left}` (fractions of the page, so they survive zoom and rebuilds), `zoomRequest {zoom}`
(Ctrl+wheel), `pointer {revision, page, x, y}` (a double-click, in PDF points, kept for SyncTeX), `findResult {current, total}`.
A page subverted by a malicious PDF can therefore say only those facts, inside those ranges. It is not the Folio bridge and shares
no code with it; the bridge schema is unchanged.

**Links.** pdf.js draws links as top-frame anchors. The view cancels every navigation away from the page and hands it to the tab's
session: http, https and mailto go to the system browser or mail client through the same gate as the HTML view (a user gesture, at
most one a second, ADR 0407); anything else (files, other schemes) is refused. Internal links move within the document.

**Keeping the place.** The session remembers the last position the page reported for the newest revision. A successful compile reads
the PDF whole into memory (shared read, closed at once; the next compile moves a new PDF over the file) and becomes a new revision;
the host sends `open` with that position. The page opens it in a second, hidden pdf.js viewer, scrolls it to the position (clamped to
the last page when the document got shorter, at the same offset into the page), and swaps it in once the page at that position has
been drawn (or after 3 s); then the old document is released. There is no frame with page 1 in between. A late layout pass of pdf.js
re-applies the position only if the reader has not scrolled since. A failed compile keeps the last good PDF on screen and marks it
**stale**.

**Theme and zoom.** The area around the pages follows Folio's light or dark theme; the pages are drawn as authored (no page colour
override). The PDF scale is the tab's content zoom (ADR 0734): 100% is the PDF's own size; zoom commands, Ctrl+wheel in the page
and the status bar all change the same zoom.

**First use: consent before download.** The Tectonic engine (21 MB, ADR 0013) is downloaded only after the user says yes. A `.tex`
tab shown in Rendered or Split, with no engine installed, shows a non-modal bar above the PDF area: "LaTeX needs the Tectonic engine
(21 MB, downloaded once from GitHub)" with **Download** and **Not now**. Download shows progress (MB of MB, then checking and
unpacking) with **Cancel** (nothing stays installed); a failure says why and offers Try again. One engine state serves every tab of
the process, so the question is asked once and one download serves all. **Not now** puts the tab in Raw; the status bar says
"LaTeX: not compiled (Tectonic not downloaded)" in every view mode; choosing Rendered or Split again asks again. The answer is not
saved: a new run of Folio asks again. Compiles then show Tectonic's own phases: TeX packages as a running count (Tectonic prints
no total), preparing the LaTeX format, compiling.

**Error panel.** Below the PDF: errors first, then warnings, in TeX's order; each row "Error: chapter.tex:12: message" as its
accessible name; Enter, a click, or UI Automation Invoke opens the file at the line in the Raw view (this tab goes from Rendered to
Split, ADR 0733; an included file opens in a tab of the same window). Problems with no file on disk (a package inside Tectonic's
bundle) are listed, dimmed and not openable. The count heading ("2 errors, 1 warning") is a polite live region.

**Find.** Ctrl+F, F3 and Shift+F3 (ADR 0824's routing) reach the PDF view when it is shown and has the keyboard, or is the only view;
the bar is the same WPF bar as the HTML view's, and the search is pdf.js's find controller (highlights in the text layer, counts
back through `findResult`). An open search runs again on a rebuilt PDF.

## Consequences

- LaTeX tabs have Raw, Rendered and Split again (ADR 0200's text-only rule is reversed); session restore keeps their view mode.
  `render_report` (MCP) says `isolated` for LaTeX, as for HTML.
- A second kind of user-content view exists; the request filter, the settings and the channel are each in one place and tested.
- The PDF bytes of the newest revision are held in memory per open view (capped at 256 MB; larger PDFs are not shown).
- Without the standard fonts, a PDF that relies on the 14 standard fonts without embedding them is drawn with system fonts.
- Export and print of `.tex` (SPEC 5.8: the compiled PDF is the export, Print prints it) are not part of this task: folio-06s.2.

## Alternatives considered

- **The WebView2 built-in PDF viewer:** rejected by the owner (ADR 0201): no position control across rebuilds, no SyncTeX, no theme.
- **pdf.js in the editor page (app origin):** pdf.js would then run next to the bridge; a pdf.js bug like CVE-2024-4367 would reach
  the bridge. Rejected by the security stance.
- **No channel at all (scripts run by `ExecuteScriptAsync` only, like the HTML view):** cannot carry scroll, double-click or find
  results back without polling; web messages with strict validation are narrower than polling a page's state.
- **The PDF from a virtual host folder mapping of `out\`:** the next compile replaces the file while the page may be reading it, and
  the mapping would expose the whole build folder; reading it into memory once serves exactly one file, read-only.

## References

- SPEC 3.4, 5.2, 5.5, 5.6, 5.8; ADR 0013, 0200, 0201, 0202, 0400, 0406, 0407, 0733, 0734, 0820, 0824
- pdf.js: https://github.com/mozilla/pdf.js (components example `examples/components/simpleviewer.mjs`); advisories
  https://github.com/advisories/GHSA-wgrm-67xf-hhpq and https://github.com/advisories/GHSA-hq66-cqwq-w95j
- Code: `src/Folio.Web/src/pdfview/`, `src/Folio.Web/vite.pdfview.config.ts`, `src/Folio.Core/Latex/PdfViewChannel.cs`,
  `src/Folio.Core/Latex/PdfViewHosting.cs`, `src/Folio.ViewModels/Latex/`, `src/Folio.App.Wpf/WebHost/PdfPreviewView.cs`,
  `src/Folio.App.Wpf/Controls/LatexBuildBar.xaml`, `LatexErrorPanel.xaml`
