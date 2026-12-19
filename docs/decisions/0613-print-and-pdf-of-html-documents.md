# 0613. Print and PDF of HTML documents: the host's export with scripts off, in the existing print view

- **Status:** Accepted (revisit); amended 2026-12-18 by [ADR 0849](0849-print-scripted-html-pages-as-shown.md): a page whose
  scripts run in the view, with script elements, now prints as the isolated view shows it (after a bounded settle); the
  scripts-off export below stays for every other case and as the fallback (folio-o6j)
- **Date:** 2026-12-11
- **Task:** folio-hgo (SPEC 5.8, 5.6)
- **Amends:** [ADR 0612](0612-print-and-pdf-scope-markdown-only.md) (HTML documents are now printed)

## Context

ADR 0612 left Print and Export to PDF to Markdown documents. An HTML document is shown in the isolated user-content view
(ADR 0400), which has no bridge and must never get one, may run the page's scripts (ADR 0405) and owns the page. Since
ADR 0630 Core can make a self-contained copy of the page (`HtmlDocumentExport.AssembleAsync`) in two forms: scripts off (no
script, `noscript` shown, `script-src 'none'`) and scripts on (the page in a sandboxed `srcdoc` frame). The hidden print
view of ADR 0611 already prints a self-contained document with scripts disabled and every request refused.

## Decision

- **What is printed.** The host's export of the page with **scripts off**, always, laid out in the existing hidden
  `PrintDocumentView` by the existing `WebViewDocumentPrinter`. The isolated view takes no part, gets nothing, and is never
  asked for anything: no bridge, no host object, no channel out of it. The text is Core's buffer (the view's text, unsaved
  edits included), confirmed with the editor first as Save does; files of the folder and remote files are embedded under
  exactly the rules of ADR 0630 (the view's resolver, the document's remote-content state, the host's public-address
  fetcher). The source file is never read for this nor written.
- **A page that draws with script prints without it.** The print view runs no script, and the page is printed as it looks
  with scripts off: what the view shows after "Disable scripts". Content that only a script creates (a chart drawn on a
  canvas, text filled in, a list built from data) is not in the PDF or on paper; `noscript` fallbacks are. When the view
  runs the page's scripts (the default) and the page has any, the user is told after a PDF export: "The page's N scripts did
  not run: a PDF shows the page as it is with scripts off, so anything they draw or change is not in it." (Print reports
  nothing, as for Markdown, ADR 0611.)
  - *Why this is acceptable for now:* the alternatives are worse. (1) Printing the scripts-on export puts the page inside a
    full-window frame, and Chromium prints a frame as one clipped box: a long page would print as its first screen. (2)
    Running the page's scripts at top level in the print view would make the print view *more* capable than the isolated view
    (modals, script navigation, storage at the print origin), contradicting ADR 0611 and 0630, and gives no point at which a
    scripted page is "finished": timers, animations and `requestAnimationFrame` (often paused in a never-shown window) decide
    what would be captured. (3) Asking the isolated view to serialize its DOM needs a channel out of it, which ADR 0400
    forbids. Pages written for Folio by agents are mostly static (reports, generated documentation), and the omission is
    reported rather than silent.
  - A follow-up for printing scripted pages as they run is filed (folio-o6j, discovered from folio-hgo); it needs a design for
    readiness and for keeping the print view no more capable than the isolated view.
- **Page layout.** The same `print.*` settings as Markdown (ADR 0610): paper and orientation for the PDF (the system dialog's
  choices for Print), margins, backgrounds, header and footer. The page's own `@media print` rules apply (a page's
  `break-after: page` is honoured: tested). Observed with the pinned runtime and pinned by a test: a page's `@page size`
  does **not** change the paper of the settings, but `@page { size: landscape }` (or `A3 landscape`) turns the sheet to
  landscape. **Backgrounds follow `print.backgrounds` and are never forced**: the forced backgrounds of ADR 0610 exist for a
  Folio theme whose light text would vanish on white; an HTML page brings its own colours and Folio does not restyle it.
- **Header and footer.** Off by default (`print.headerAndFooter`). When on, the header title is the tab's title (the file
  name, as for Markdown, not the page's `<title>`), the date is the engine's, and the footer URI is blank (never the print
  view's made-up address).
- **Omissions.** After a PDF: the files, frames and objects the page refers to that are not included (ADR 0630's list,
  at most 10 lines) and the scripts line above. Remote content blocked by the document's policy is not an omission.
- **Commands.** `CanExportPdf` / `CanPrint` are true for Markdown and HTML documents; CSV, LaTeX and plain text stay
  disabled. No change to the File menu items themselves (they follow the commands).

## Consequences

- HTML documents can be printed and exported to PDF with no new WebView2, no new permission and no bridge change.
- A page whose content is drawn by its scripts prints incomplete (the user is told after a PDF); a follow-up is filed.
- The page's `@page` paper size is ignored and its landscape orientation is honoured: engine behaviour, not a Folio rule;
  a runtime update could change it (the test would notice).

## Tests

- ViewModels `PrintExportTests` (HTML section, 8 cases): commands enabled for HTML tabs and not for CSV, LaTeX or text; no
  editor page needed; the printer gets the scripts-off export (no `script`, no frame, `script-src 'none'`, `noscript`
  shown, the folder's stylesheet inline); the scripts message only when the view runs scripts; missing files reported;
  backgrounds follow the setting and are never forced; Print takes the buffer with unsaved edits and never writes the
  document; an unconfirmed editor text stops the print; no print service is reported.
- WPF `DocumentPrintingTests` (3 new): Core's scripts-off export of `fixtures/html/export-site` (a copy) in the real print
  view: images decode, the fixture font loads, the imported stylesheet applies, `noscript` shows, no script exists or ran,
  nothing but the engine's favicon probe is requested; a page with its own print stylesheet becomes exactly 3 A5 pages; the
  `@page` behaviour above.
- FlaUI `ExportPdfTests.File_Export_PDF_writes_a_pdf_of_an_html_document_and_reports_that_its_scripts_did_not_run`.

## Not verified

Printing an HTML document to a physical printer; the system print dialog with an HTML document (same code path as
Markdown, not driven by any test).

## References

SPEC 5.6, 5.8; ADR 0400, 0405, 0610, 0611, 0612, 0630.
