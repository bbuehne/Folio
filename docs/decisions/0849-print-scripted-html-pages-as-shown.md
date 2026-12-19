# 0849. Print and PDF of scripted HTML pages: the isolated view prints its own page, after a bounded settle

- **Status:** Accepted (owner confirmed q60 and q61, 2026-12-19: a brief light view while printing is fine; Print follows the Disable scripts box)
- **Date:** 2026-12-18
- **Task:** folio-o6j (discovered from folio-hgo; SPEC 5.8, 5.6)
- **Amends:** [ADR 0613](0613-print-and-pdf-of-html-documents.md) ("what is printed": a page whose scripts run in the view now
  prints as the view shows it; the scripts-off export stays for every other case)

## Context

ADR 0613 prints an HTML document from the host's scripts-off export in the hidden print view (ADR 0611), so anything a page
draws with script is missing, and the user is told after a PDF. It left three questions:

1. **Pagination.** The scripts-on export (ADR 0630) puts the page in a sandboxed `srcdoc` frame; Chromium prints a frame as one
   clipped box, so a long page prints as its first screen. Only a **top-level** document is paginated by the print engine (the
   print view's tests pin this: a page with its own print stylesheet becomes exactly 3 A5 pages).
2. **Capability.** Running the page's scripts at top level in the print view would make the print view more capable than the
   isolated view (a second origin with storage, no sandbox CSP, its own request rules). ADR 0400 also forbids any channel out
   of the isolated view.
3. **"Finished".** A scripted page has no end: timers, `requestAnimationFrame`, fetches. In a never-shown window Chromium
   throttles timers and pauses `requestAnimationFrame`, so a hidden copy of the page may never draw what the user sees.

Checked in the WebView2 docs (1.0.4370.26): `CoreWebView2.PrintToPdfAsync` / `PrintToPdfStreamAsync` / `PrintAsync` print "the
current page" with the given `CoreWebView2PrintSettings`; only one PDF print at a time per view. The docs say nothing about
pagination; that a top-level document is paginated with its `@media print` and `@page` rules is the engine behaviour the print
view already relies on and tests (ADR 0613). `CallDevToolsProtocolMethodAsync` with `Page.createIsolatedWorld` and
`Runtime.evaluate` is how the host already reads the isolated view's selection (ADR 0623), and `Emulation.setEmulatedMedia` is
how the print view asks for the light colour scheme (ADR 0614).

## Decision

**When the view runs the page's scripts and the page has any, Print and Export to PDF print the isolated view's own page, as it
is shown, after a bounded settle.** Nothing else changes: a page with scripts off, or without script elements, prints the
scripts-off export exactly as in ADR 0613 (the two look the same, and that path is the one tested end to end).

- **What is printed.** `PrintToPdfStreamAsync` (PDF) or `PrintAsync` (paper, after the system dialog, ADR 0611) called by the host
  on the isolated view's own `CoreWebView2`: the top-level document the user is looking at, so the engine paginates it, applies
  its `@media print` and `@page` rules and runs its `beforeprint`/`afterprint` handlers, as a browser's Print does. Page layout,
  header and footer, and backgrounds are the same `print.*` settings as for the export (ADR 0610, 0613); the footer URI is blank
  and the header title is the tab's title.
- **When it is used.** All of these hold, else the export is printed (below): the tab's view mode is Split or Rendered; the view
  exists and is shown (so timers and animation frames run normally); the view is not paused for a large file
  (`LiveReloadPaused`, folio-8gx.9) and is showing the current text: unsaved typing still inside the 700 ms edit delay is loaded
  at once, and the print waits for that load.
- **Settle (when is the page "finished").** The host reads a fixed probe (`UserContentScripts.ReadPrintReadiness`, a constant)
  in a fresh isolated world named `folio-print` every 200 ms: `document.readyState`, images not yet complete, `document.fonts`
  status, the number of elements, the document's scroll width and height and the length of the body's text. The host adds what
  only it knows: the view's requests still being answered (folder files and remote fetches through the host's proxy, ADR 0407;
  WebSockets and WebRTC cannot be opened, ADR 0820). The page is **settled** when the current text has loaded, the document is
  `complete`, no image, font or request is pending, and the shape (elements, size, text length) has not changed for **500 ms**.
  The wait is capped at **10 s**: then it prints what is there, and after a PDF says "The page was still changing after 10
  seconds: the PDF shows it as it was then." An animation that only repaints (canvas, CSS) does not count as change, so such a
  page settles and prints one frame of it. A page that never settles (a growing log, a ticker that adds elements) costs the user
  10 s once per print. The decision is pure Core (`PrintSettle`) and tested with fake samples and a fake clock.
- **Light colour scheme.** With `print.theme` light (the default, ADR 0614) the host sets `prefers-color-scheme: light` on the
  view (`Emulation.setEmulatedMedia`) **before** the settle, so a page that redraws for the scheme does so before it is printed,
  and removes it afterwards (also on failure or cancel). While a print is prepared, and while the system print dialog is open,
  the view shows its light variant when the system is dark.
- **The reader's place (folio-eeb).** The engine lays the shown page out for paper in place and leaves it scrolled to the top
  (seen with a real view: the page's own log reads "beforeprint at 1500", "afterprint at 0"). The view therefore reads its scroll
  position before the print (the same `UserContentScripts.ReadScroll` a reload uses) and puts it back afterwards with
  `UserContentScripts.RestoreScroll`, also when the print failed or timed out (then once the engine is done), but not when a load
  of the document started meanwhile (that load keeps the place itself, ADR 0402). `ILivePrintTarget.PrintAsync` does this
  around the printer's call.
- **Fallback.** When the view cannot be printed (Raw view, not shown, paused for a large file, the current text did not load
  within 10 s, the view never gave a readable answer, or the tab has no view), the scripts-off export is printed as in ADR 0613,
  and after a PDF the scripts line is preceded by why: "The page could not be printed as the rendered view shows it, because the
  view <reason>." Print reports nothing, as before.
- **The choice stays the user's.** "Print without scripts" is the existing per-document **Disable scripts** check box (ADR
  0405): with it, the view and the printout both show the page without scripts. No new option, setting or menu item.

## Security argument: the print path is no more capable than the isolated view

The isolated view prints itself, so there is no second page to compare: same environment, process, thread, origin
(`<hash>.folio-user.invalid`), CSP sandbox (no modals, so the page's own `window.print()` stays blocked; no downloads, popups or
top navigation), `Permissions-Policy`, request filter (folder scope, dot names and links refused, remote content only when the
document allows it, only to public addresses through the host's fetcher), lockdown settings and handlers (ADR 0400 to 0407,
0820). Nothing is added to the view: no bridge, host object, web message, injected page script, permission, window or new
WebView2. What the host does:

- **Reads**, in an isolated world, with a constant script (the page's scripts cannot replace what it calls); nothing from the
  document or the page is put into a script or a protocol message (ids are JSON values). The answer is **untrusted**: it is
  parsed as a fixed shape of bounded numbers; a forged answer can only end the wait early or keep it to the 10 s cap, and the
  page controls what it draws anyway. The same pattern as ADR 0623.
- **Prints.** The host starts the print; the page cannot start one or observe more than a browser lets any page observe
  (`beforeprint`, `afterprint`, `matchMedia('print')`, the emulated colour scheme). The PDF is made by the engine for the host,
  written by `PdfExportFile.Write` (checked `%PDF-`, atomic, never the source) and capped at 256 MiB; the call is bounded by a
  120 s timeout so a page that blocks in `beforeprint` fails the job instead of holding it. A printed page can contain only what
  the page could already show on screen, and its links are what the view already lets the user click (the export's PDF keeps
  links too).
- **Nothing is triggered by the page.** The host reads and prints only on the user's Print or Export to PDF.

Rejected because they would cross the boundary: running the page's scripts at top level in the print view (ADR 0613 alternative
2); serializing the view's DOM to the host and printing that (a channel out of the view whose output must then be re-sandboxed,
and canvas, shadow DOM and form state are lost).

## Consequences

- Charts, filled-in text and generated lists that the user sees are in the PDF and on paper. Pages that lay out for the screen
  only (a 100 vh app shell with its own scrolling panes) print what fits, as in a browser; a canvas drawn for the screen width
  is scaled or clipped by the engine unless the page redraws it in `beforeprint`.
- The scripts-off export path, its tests and its omissions report (files the page refers to that could not be included) are
  unchanged and still used for script-free pages and for the fallback. A live print reports no missing files: the page shows
  what it loaded.
- A PDF of a scripted page can take up to 10 s longer (the settle); a settled page takes about 0.5 s.
- An agent rewriting the file during the settle reloads the view; the print waits for the new text (it is the current text).

## Platforms

- **Logic:** Core (`PrintSettle`, the probe constant and its parser `PrintReadiness` in `UserContentScripts`/`Folio.Core.Preview`)
  and ViewModels (`HtmlPreviewSession.PrepareLivePrintAsync`, the `IHtmlViewPrinting` seam, `DocumentTabViewModel` choosing live
  or export); the WPF view only runs the probe, sets and removes the emulated scheme, and counts its requests in flight; the WPF
  printer prints the view's own `CoreWebView2` (`IPrintablePage`).
- **Platform services:** printing through `IDocumentPrinter` (WebView2 printing today); the probe through `IHtmlViewPrinting`
  (WebView2 DevTools isolated world today).
- **macOS:** `WKWebView.printOperation(with:)` paginates the view's own top-level document (`NSPrintOperation`), and
  `WKWebView.createPDF` makes a single-page PDF, so the PDF would be made through a print operation saving to a file; the probe
  runs with `evaluateJavaScript(_:in:in:)` in a Folio `WKContentWorld`; the colour scheme through the view's `appearance`. Not
  checked against current Apple pages: verify when the port starts.
- **iOS companion (iPhone, iPad):** desktop only for now; if the companion shows HTML documents, `UIPrintInteractionController`
  with the web view's `viewPrintFormatter()` paginates the shown page; same probe.
- **Data and protocol:** nothing stored, no protocol change. The probe's answer is JSON of numbers and one string, OS-neutral.
- **Web layer:** not involved (the isolated view shows the user's page, not Folio's web layer).
- **Linux (later):** WebKitGTK `WebKitPrintOperation` prints the view's page; `webkit_web_view_evaluate_javascript` with a world
  name for the probe.

## Alternatives considered

- **Ask the user each time ("Print as shown" or "Print without scripts").** One more dialog on every print of a scripted page,
  for a choice the Disable scripts box already offers and that matches what the user sees. Revisit if the owner wants it.
- **A hidden, scripted copy of the page in the print view.** Paused animation frames and throttled timers in a never-shown window
  decide what is drawn, the copy would need the view's whole request filter and sandbox duplicated, and the page's scripts would
  run twice (twice the remote requests, and any side effect of the page).
- **The scripts-on export in the print view.** The `srcdoc` frame prints as one clipped page (ADR 0613).
- **Settle by a fixed delay.** Either too short for pages that fetch, or slow for every page; the probe ends as soon as the page
  is quiet.
- **`Page.printToPDF` through DevTools.** The same engine path as `PrintToPdfStreamAsync`, without the header/footer title and
  the WebView2 print settings Folio already maps; no gain.

## Tests

- Core `PrintSettleTests` (29 cases): settled only when loaded, complete, nothing pending and the shape quiet for 500 ms; any
  change of elements, width, height or text length restarts the quiet time; pending images, fonts, an incomplete document or host
  requests hold it; the 10 s cap gives "still changing", or "not loaded" when the view is not showing the current text then; a
  reload or an unreadable answer restarts the quiet time; forged, missing, negative, fractional, huge and malformed probe answers
  are not understood; the probe constant has the fixed fields and the world name.
- ViewModels `HtmlLivePrintTests` (13; fake `IHtmlViewPrinting` and printer, fake clock): a scripted page prints the live view
  after 600 ms with the light scheme set and then removed and nothing reported; `print.theme` document leaves the scheme alone; a
  never-settling page prints at 10 s with the "still changing" note; requests in flight hold it; typing inside the edit delay is
  loaded first (and the edit timer dropped); Raw view, a view not on screen, not attached or absent, a view that never loads, one
  that never answers and one paused above the preview limit fall back to the scripts-off export with the reason; scripts off
  or no script elements never touch the view; a printer failure and a cancelled settle still remove the scheme. The existing
  `PrintExportTests` HTML cases (no view) still pass with the reason "is not open" added.
- App.Wpf (window-free) `HtmlViewPrintTests` (4): the DevTools messages (world name `folio-print` without universal access, the
  constant probe by value, the colour scheme set and cleared), the printer's live-target selection (a foreign `IPrintablePage`
  is refused), and the 256 MiB PDF cap and 120 s timeout.
- App.Wpf real WebView2 (folio-eeb), in `HtmlPreviewTests.Print.cs`: the real isolated view, `PrepareLivePrintAsync` and the real
  `WebViewDocumentPrinter` live path, as Export to PDF uses them; page files written to the temp folder; the profile's colour
  scheme set to dark by the test so the light emulation and its removal can be seen whatever the machine prefers. (1) A page
  whose HTML shows nothing and whose script writes three sections, fills a canvas and, in `beforeprint`, writes which scheme it is
  laid out for: the view settles (not "still changing"), the PDF has exactly 3 A5 pages (the page's `break-after` print rule; the
  settings' paper), contains the script's text (decoded through the fonts' ToUnicode maps by the test helper `PdfText`) and the
  canvas colour (an image in the PDF), and "SCHEMELIGHT", never "SCHEMEDARK"; afterwards the page is dark again (emulation
  removed), the zoom factor is unchanged, and the view is back at its scroll position. (2) The page's own `window.print()` does
  nothing (no `beforeprint`: the sandbox without `allow-modals`), and the host's print of the same view gives a PDF and runs
  `beforeprint`. (3) A page that spins 8 s in its first `beforeprint`, with the printer's bound set to 2 s
  (`WebViewDocumentPrinter.LiveTimeout`, an init-only property defaulting to `LivePrintTimeout`, 120 s): the job fails after
  2.0 s with the timeout message; the printer prints another document at once; after the page lets go the light emulation is gone
  and the same view prints again with its text. Window-free `PdfTextTests` (1) pins the helper on a hand-made PDF.

## Not verified

- Paper printing of a live view (`PrintAsync`): it needs the system print dialog and a printer, so only the PDF path is tested
  with a real view. Both share `ILivePrintTarget.PrintAsync` (scroll restore) and the timeout; the sandbox result is the
  engine's, not the call's, so it is expected to hold for `PrintAsync` too, but that was not seen.
- Seen locally (2026-12-19, owner's machine, test windows off-screen, never activated): the sandbox, pagination, script text,
  light scheme, timeout and "later prints work" results above; and the scroll loss (the page at 0 after the print), which led to
  the restore. Not seen locally because of the machine-load limit on runs: the final versions of test (1) with the restore and
  with the canvas colour read from the image samples (the run before the last fixes showed the canvas as a 240 x 80 Flate image
  in an ICC-based RGB space, and the scroll at 0); CI is the first place where they run.
- Whether the view flickers while the engine lays it out for paper: not observable from a test (the window is off-screen).
- Whether the view's zoom changes the printed size: the test only checks that printing does not change the zoom.
- Whether a reload clears the emulated scheme (only matters when the release failed): not tested.
- With a page that never lets go of `beforeprint` (an endless loop), the job fails at 120 s and the printer is free, but that
  view's renderer stays busy and its next print waits on it again; the view recovers only when the page is reloaded. Not tested
  beyond the bounded 8 s case.
- The settle thresholds (200 ms samples, 500 ms quiet, 10 s cap) are judgement, not measured on real pages.

## References

- SPEC 5.6, 5.8; ADR 0400 to 0407, 0405, 0610, 0611, 0613, 0614, 0623, 0630, 0820, 0842; Beads folio-o6j, folio-hgo.
- https://learn.microsoft.com/microsoft-edge/webview2/reference/winrt/microsoft_web_webview2_core/corewebview2 (PrintToPdfAsync,
  PrintToPdfStreamAsync, PrintAsync, CallDevToolsProtocolMethodAsync; 1.0.4370.26)
- https://learn.microsoft.com/microsoft-edge/webview2/how-to/print
- https://chromedevtools.github.io/devtools-protocol/tot/Page/#method-createIsolatedWorld ;
  https://chromedevtools.github.io/devtools-protocol/tot/Emulation/#method-setEmulatedMedia
