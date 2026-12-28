# 0892. Print and PDF on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- Export to HTML, Export to PDF and Print (ADR 0600, 0610 to 0614, 0630, 0849) are portable up to `IDocumentPrinter`. Folio for Mac had no
  printer.
- WebKit has no call that makes a paged PDF. UIKit's print formatter of a web view does the paging, for a PDF and for the print panel.
- Tried in a small app first: a web view that is never shown is laid out well, with page breaks, backgrounds and the light variant.
  Drawing its pages loses the links, WebKit does not paint `@page { background }`, and the main thread waits for the page's process
  without a limit: a page with an endless `beforeprint` handler held the whole app.

## Decision

- **File, Export to HTML..., Export to PDF..., Print...** (Control+Command+P, ADR 0871). The words, questions and written files are those of
  Windows.
- **The document is laid out in a web view that is never shown** (`PrintWebView`). It gets the exported file from memory, runs no script of it,
  refuses every other address, and has the three locks of ADR 0820. A page with running scripts is printed from the view on screen (ADR
  0849), and the reader's place is kept.
- **Folio draws what WebKit does not:** the colour of a dark sheet up to the edge of the paper (`ExportedTheme.SheetColor`), title and date
  at the top and the page number at the bottom. Header and footer stand in the margin, so with them it is at least 30 points.
- **Links work in the PDF.** They are read from the PDF WebKit makes for the formatter and added to each page: web and mail addresses, and
  links inside the document. A relative link to another file is left out; it would name Folio's own address of the document.
- **Print uses the paper and orientation of the panel,** and the document is laid out again when they change. A page with running scripts is
  made into a PDF first, on the paper of the settings, and the panel gets that PDF: the panel asks for pages again and again, and each time
  the page could hold Folio.
- **A watchdog ends the process of a page that keeps Folio waiting** for 10 seconds (60 for a document without scripts), counted anew for
  each sheet of paper. Folio stands still until then, then says so, and the view loads again.
- **Not public API,** as with ADR 0820: `_printedDocument` (the links) and `_webProcessIdentifier` (the watchdog). On a macOS without the
  first a PDF has no links; without the second a page with running scripts is not printed, and the message says to turn its scripts off.
- **Settings, Print and PDF** has the six settings of Windows (ADR 0891).

## Consequences

- An exception in the key watch of the Settings window no longer ends Folio: it is logged and the key goes on.
- The print panel asks for pages on a thread of its own, which UIKit allows. The thread check of a debug build is off while the panel is open.
- A PDF has no outline and no tags for screen readers.
- LaTeX (until ADR 0894, which compiles on the Mac): the Mac app cannot compile yet. Export to PDF and Print of a `.tex` file say exactly that and do nothing. The shell states it when
  it attaches its printer; Windows keeps its own advice.
- Tested by hand on macOS with a test copy: a Markdown document with picture, code, table, alert, math, diagram and links as PDF, light,
  and dark in landscape with header and footer; an HTML file on A4 landscape; one with scripts and a canvas; one with an endless
  `beforeprint`; Export to HTML of an HTML file; Export to PDF of a `.tex` file; the panel
  with a document and with a page with scripts, its landscape layout, and Cancel; the settings page.
- **Not tested:** printing on paper, and Save as PDF in the panel; other paper in the panel; high contrast; a very long document; a document
  with frames; quitting or closing the window while the panel is open; the key of Print; VoiceOver.
- `PrintSheetTests`, `ExportedThemeTests`, `LatexPrintExportTests` and `MacSettingsTests` cover the portable part. No
  automated test covers the Mac views.

## Platforms

- **Logic:** `PrintSheet` and `ExportedTheme.SheetColor` in Core; everything before `IDocumentPrinter` was portable.
- **Platform services:** `IDocumentPrinter` (`MacDocumentPrinter`), `IHtmlViewPrinting` (`HtmlPane`).
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** the same UIKit classes; ending the page's process is not possible there.
- **Data and protocol:** nothing new. The Mac reads and writes the same `print.*` keys.
- **Web layer:** unchanged.
- **Linux (later):** needs a printer of its own.

## Alternatives considered

- **`WKWebView.createPDF`:** one endless page, in the style of the screen.
- **Always give the panel a finished PDF:** simple, but its paper and orientation would only scale the pages.
- **Keep a page from hearing `beforeprint`:** pages use it to get ready for paper, and a page can hang without it.

## References

- ADR 0610 to 0614, 0811, 0820, 0830, 0849, 0871, 0888, 0891
