# 0830. LaTeX Export to PDF and Print use the compiled PDF; Print goes through the engine's PDF viewer in the hidden print view

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16
- **Task:** folio-06s.2
- **Builds on:** [ADR 0201](0201-latex-back-in-scope.md), [ADR 0202](0202-latex-compile-service.md),
  [ADR 0203](0203-pdf-view-pdfjs.md), [ADR 0611](0611-print-the-export-document-in-a-hidden-locked-down-webview2.md),
  [ADR 0829](0829-latex-build-folder-pruning.md)

## Context

SPEC 5.8: for LaTeX, "the compiled PDF is the export; Print prints the PDF". Until now `CanExportPdf` and `CanPrint` were false
for `.tex` (ADR 0612). Three things needed deciding: which PDF is exported and when the command refuses; what happens with
unsaved edits; and how a finished PDF is printed, since every other document prints by laying HTML out in the hidden print
view (ADR 0611) and Folio has no printing path for a PDF.

## Decision

**Which PDF.** The newest compile's PDF, from the tab's PDF view session (`LatexPreviewSession.GetCompiledPdf`): the bytes it
read into memory when that compile succeeded (ADR 0203). Never the build folder: the startup pruner (ADR 0829) may remove a
folder, and the next compile moves a new PDF over the file; the in-memory copy is exactly what the view shows and is not
touched by either. Export writes those bytes unchanged through `PdfExportFile.Write` (the atomic writer of every PDF export:
temp file beside the target, then replace; never over the source document; same Save As dialog, title and overwrite rules).

**When there is no current PDF, the command says why.** The commands stay enabled for every `.tex` tab (like the other
exports, which explain in an error dialog when the page is not ready); on use they show "Could not export ... / Could not
print ..." with the reason and "Nothing was written/printed":
- the PDF view was never shown (no session): "Show the document in the Rendered or Split view to compile it";
- the engine is not installed, declined, downloading or failed: LaTeX is off / still downloading / could not be downloaded;
- a compile is running or waiting, or the document was saved and its compile has not reported yet: try again when it finishes
  (the PDF in memory may not match the saved file);
- the newest compile failed: the PDF shown is stale ("from an earlier version"), or there is no PDF at all.
A disabled menu item could not say which of these applies, so it is not used. The state is checked before the Save As dialog
and again after it, so a compile that fails while the dialog is open is caught before anything is written.

**Unsaved edits: ask, do not build.** Tectonic compiles the saved file; Folio never saves for the user. With unsaved edits the
command asks first ("Export the compiled PDF?" / "Print the compiled PDF?": the PDF does not have the unsaved changes; save
and let it compile to include them, or go on with the PDF as it is). No stops before anything happens. Asking before (not a
note after) matters most for Print, where paper is spent.

**Print: option (b), the engine's built-in PDF viewer in the hidden print view.** `IDocumentPrinter.PrintPdfAsync` shows the
same WPF `PrintDialog` as every Folio print (page range bounded by the page count pdf.js reported for that revision, when
known), then loads the PDF into a `PrintDocumentView` of the user-content environment and calls `CoreWebView2.PrintAsync` with
the dialog's choices (`PrintJobChoices.Apply`) and the PDF's own pages: no margin, header or footer added
(`WebViewDocumentPrinter.PdfAsIs`). The view keeps the print view's lockdown (ADR 0611): never shown, scripts off, no web
messages or host objects, no downloads, popups, permissions or dialogs, the ADR 0820 no-network browser arguments. Its request
filter serves only `https://folio-print.invalid/document.pdf` (GET, any resource kind, because the viewer may fetch it again),
lets the engine's own viewer files (`chrome-extension://`, `edge://`) load from inside the browser, and refuses everything
else; the top level may only be the PDF, a frame only the PDF, the engine viewer or `about:blank` (`PrintDocumentView.Classify`
and `MayNavigate`, pure and unit tested). The HTML print document keeps its old, narrower rules.

Options weighed:

| | (a) pdf.js page | (b) engine PDF viewer + `PrintAsync` (chosen) | (c) `Windows.Data.Pdf` + WPF/XPS |
|---|---|---|---|
| Quality | Raster. pdf.js prints by drawing each page to a canvas and printing images (its generic print service, default 150 DPI); `pdfjs-dist`'s components ship no print service, so Folio would write one. 300 DPI letter is ~33 MB per page in memory | Vector: the engine prints the PDF's own content (text, fonts, vector graphics) at the printer's resolution | Raster: pages rendered to bitmaps at printer DPI, then XPS |
| Safety | Same pdf.js and sandbox as the view (ADR 0203), but needs new channel messages and a print mode in the page | A second PDF engine (Chromium's PDFium) on untrusted bytes, but inside the sandboxed browser of the user-content environment, no network, no bridge, scripts off, alive only for the job | A PDF parser **in Folio's own process**, with the user's full rights, on a PDF compiled from untrusted `.tex`: the worst exposure of the three |
| Consistency | Same Windows dialog only if the host drives it | Same `PrintDialog` -> `PrintJobChoices` -> `PrintAsync` path as Markdown and HTML | Different job path (XPS document writer) |
| Code | Page print mode, channel v1 change, memory handling | ~100 lines on the existing print view | Project TFM change to `net10.0-windows10.0.x` (and every project referencing App.Wpf), WinRT interop, pagination code |
| Testability | Vitest for the page, WebView2 for the job | Pure rules tested headless; load + engine layout tested with a WebView2 on CI | Renderer testable headless, job not |

ADR 0201 / q36 rejected the Edge viewer for **display** (no reading position across rebuilds, no SyncTeX, no theme); none of
these apply to a one-off print job in a window nobody sees. Display stays pdf.js.

## Consequences

- `IDocumentPrinter` gained `PrintPdfAsync(PdfPrintRequest)` (implementations: `WebViewDocumentPrinter`, test fakes).
- A `.tex` tab whose PDF view was never shown cannot export or print until it is (the session holds the PDF). Starting a
  compile from the command was rejected: it would bypass the consent bar of ADR 0203.
- An agent's on-disk change starts a compile the session learns about only from the build's first progress report; an export in
  the gap of milliseconds before it gets the previous (still newest successful) PDF.
- The Export of a LaTeX document has no omissions message: nothing is laid out again.

## Not verified (revisit triggers)

Window and WebView2 tests do not run on the development machine (driver crash risk); they run on CI. Unverified here: that the
engine's PDF viewer loads a PDF from `WebResourceRequested` in a view with scripts off (`DocumentPrintingTests`'s new
PDF test checks it, laying the pages out through `PrintToPdfStreamAsync`), that `PrintAsync` prints a PDF shown by the viewer
(no printer on CI), and that turning scripts off also turns PDF JavaScript off in the engine (believed from Chromium's
behaviour, not confirmed in Microsoft's documentation). If CI shows the viewer cannot load or print in this view, the fallback
is (a), raster through pdf.js at 300 DPI, with an amendment here.

## References

- WebView2 printing: `CoreWebView2.PrintAsync`, `PrintToPdfStreamAsync`, `CoreWebView2PrintSettings`
  (https://learn.microsoft.com/microsoft-edge/webview2/how-to/print, reference for `CoreWebView2`, read through Context7
  2026-12-16). The documentation says "Print the current web page" and does not mention PDF documents.
- pdf.js print service (`web/pdf_print_service.js`: pages to canvas at `printResolution`, default 150 DPI, then images and
  `window.print`), via Context7 (DeepWiki of mozilla/pdf.js, "Print Service"), 2026-12-16.
- Code: `src/Folio.ViewModels/DocumentTabViewModel.LatexPrint.cs`, `src/Folio.ViewModels/Latex/LatexPreviewSession.cs`
  (`GetCompiledPdf`), `src/Folio.ViewModels/Shell/IDocumentPrinter.cs`, `src/Folio.App.Wpf/WebHost/WebViewDocumentPrinter.cs`,
  `src/Folio.App.Wpf/WebHost/PrintDocumentView.cs`.
- Tests: `tests/Folio.ViewModels.Tests/Latex/LatexPrintExportTests.cs`, `PrintExportTests`, `tests/Folio.App.Wpf.Tests/PdfPrintRulesTests.cs`,
  `DocumentPrintingTests`, `tests/Folio.Core.Tests/Export/PdfExportFileTests.cs`, `tests/Folio.UiTests/LatexPdfUiTests.cs`.

## Amendment 2026-12-16: waiting for the PDF viewer

Main CI 49864362647 and 49864591793 failed the PDF print-view test with E_HANDLE from `PrintToPdfStreamAsync`: the engine's PDF
viewer attaches after the page's navigation completes, and with scripts off nothing tells the host when it is ready. Print had the
same race (it calls `PrintAsync` right after loading). Both now go through `PrintDocumentView.WhileViewerStartsAsync`: only
E_HANDLE is retried (50 ms, doubling to 500 ms, within the load timeout), each retry is logged, and any other failure is never
repeated, so a print never runs twice. Tested with fake requests (retry then success, give up at the limit, no retry of other
errors) and by the WebView2 test on CI.

## Amendment 2026-12-16 (2): waiting for the layout, not only the viewer (folio-l3a)

Main CI 49964680452 then showed a print to memory that succeeded with 1 page of a 3-page PDF: the viewer had attached but
not laid the document out, so a real Print at that moment could print one page. Print now first probes with a print to memory
until the engine lays out the page count the PDF view reported (or, if unknown, the same non-zero count three times), within the
load timeout, and fails with a clear message otherwise; only then it calls `PrintAsync`. The probe costs one extra layout per
print. Unit tests cover the wait (reaching the count, timing out with too few pages, the unknown-count rule) and the page counter.
Shipped broken in 0.9.7.
