# 0894. The LaTeX PDF view on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- Compiling (ADR 0202), the question before the download (ADR 0013, 0203), SyncTeX (ADR 0848), the search (ADR 0824) and the problem list
  (ADR 0861) are portable. The view of the PDF was WebView2 and WPF. Folio for Mac opened a `.tex` file as text only.
- WebKit answers only a scheme of the app's own, and the page of that scheme has the origin "null".
- The current build of pdf.js uses JavaScript functions that the WebKit of macOS 14 and 15 does not have.

## Decision

- **The view is Folio's pdf.js page in the closed web view of the HTML view** (ADR 0820): no network through a content rule list, a proxy
  where nothing listens, and peer connections switched off. Where that switch is missing, the PDF is not shown, because the page would
  run pdf.js on a file that may be hostile; Export to PDF still saves it.
- **`folio-pdf://` stands for the `https` address of Windows.** `PdfViewHosting` keeps every rule and header; `PdfViewWebKit` only
  translates. The messages are version 1 of the same channel, as JSON text, taken only from Folio's page in the main frame.
- **The page makes the pdf.js worker itself.** For an origin "null", pdf.js would wrap the worker in a `blob:` address, which the page's
  policy forbids. The policy stays as it is.
- **The Mac's build contains the legacy build of pdf.js,** which brings the missing functions (core-js, MIT). Windows keeps the current build.
- **`RenderedPane` is what the HTML and the PDF pane share** in a tab. The bars, the find bar and the list of problems are native.
- **The wording of the download question is the approved one.** Not now goes back to the text.
- **Print and Export to PDF use the compiled PDF** (ADR 0832, 0892).
- **View > Jump to PDF** shows the caret's line in the PDF.
- When a rebuilt PDF is swapped in, the keyboard stays where it was. This is a change for Windows too, see below.

## Consequences

- **Signature of the engine, seen on macOS 27.2, Apple silicon:** the downloaded file has only the linker's ad-hoc signature. Folio, which is
  not sandboxed, writes it without a quarantine mark, and macOS runs it. `spctl --assess` rejects it. A sandboxed Folio's files would be
  marked, so this has to be looked at again with the installer. Folio takes nothing away and works around nothing.
- **What changes on Windows:** (1) When a rebuilt PDF replaces the one that has the keyboard, the new one gets it, so Page Down goes on
  working. When the editor, the folder tree or the find box has the keyboard, the page takes nothing; the new PDF gets it when the user
  comes back to the page. The first PDF gets it too, when the page had the keyboard before there was a PDF. (2) `main.ts` finds WebView2 through `host.ts`; the messages are the same. (3) Nothing else: the build of pdf.js
  and the way it makes its worker stay as they were.
- Tested by hand on macOS with a test copy: the question, Not now, Download, Cancel during the download (nothing stays but the lock file);
  the first compile (303 files, 94 s) and later ones (about 0.5 s); a document of two files with a picture; search with matches on pages not
  drawn yet; Page Down, also in the first PDF of a document that opens in the rendered view, and after a rebuilt PDF came in; Jump to PDF; an error with its list, the old PDF marked as stale, a press on the error, the repair; a link inside
  the PDF; Export to PDF (the same bytes); the print panel, cancelled; dark theme; the end of the page's process, after which the PDF came
  back; quitting during a compile (no process stays).
- A link to a web site reached Folio and was refused when a script had clicked it (ADR 0403).
- **Not tested:** a real mouse in the PDF, and so the question before a web link, the jump from the PDF to the text by double-click, and
  zoom with the wheel; Page Down after a menu command chosen by hand; Escape, Tab and the arrow keys in the find bar and the list; VoiceOver; macOS 14, 15 and 26; an Intel Mac.
- WebKit's process ends when a helper program presses a link of the page while Folio is in the background. The crash is in macOS's own code
  (`_synthesizeMouseClick`), and Folio draws the PDF again. After the same program chose a menu command in the background, keys sometimes reached neither the PDF
  nor the text editor until the next press of a button. The PDF had the keyboard all that time, so this looks like an effect of the program.
- `PdfViewWebKitTests` and `host.node.test.ts` cover the address and the channel, `reveal.test.ts` the keyboard at a swap. No automated test covers the Mac views.

## Platforms

- **Logic:** `LatexPreviewSession`, `LatexEngineViewModel`, `PdfViewHosting`, `PdfViewChannel`, portable.
- **Platform services:** `MacLatex` puts the engine together; `PdfContentView` and `PdfPane` are the view.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** the page and the scheme would work; an app there cannot start the engine.
- **Data and protocol:** nothing new.
- **Web layer:** `host.ts` finds WebView2 or WebKit. `build:webkit` also builds the PDF page.
- **Linux (later):** another host in `host.ts`, and a scheme or address of its own.

## Alternatives considered

- **PDFKit:** native, but a second viewer with its own search, positions and rules, and hostile files would be read inside Folio's process
  instead of WebKit's closed one.
- **Allow `blob:` workers in the page's policy:** one line, but it opens the policy for every PDF.
- **The current pdf.js with macOS 26 as the minimum:** ADR 0850 supports older versions.

## References

- SPEC 5.5, ADR 0013, 0202, 0203, 0403, 0820, 0824, 0829, 0830, 0832, 0848, 0850, 0861, 0892
