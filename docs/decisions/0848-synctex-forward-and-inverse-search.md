# 0848. SyncTeX forward and inverse search

- **Status:** Accepted (revisit)
- **Date:** 2026-12-18

## Context

SPEC 5.5 lists SyncTeX (source to PDF and back) as a stretch item; ADR 0201 brought it back with LaTeX; folio-7kw.5. What was
already there: the compiler runs Tectonic with `--synctex` and moves `<stem>.synctex.gz` into the build folder's `out\` with the
PDF (ADR 0202); the PDF view's channel had a `pointer` message for a double-click, unused (ADR 0203).

Facts checked:

- Tectonic V1 CLI: `--synctex` "Generate SyncTeX data" (Tectonic docs, `docs/src/ref/v1cli.md`, via Context7). The file is
  written to `--outdir` beside the PDF.
- The SyncTeX file format: `synctex(5)` in the SyncTeX distribution (MIT licence): a preamble (`SyncTeX Version`, `Input:tag:name`,
  `Magnification`, `Unit`, `X Offset`, `Y Offset`), `Content:` with sheets `{n` ... `}n`, boxes `[` `(` with `link:point:size`,
  void boxes `v` `h`, one-line records `k` `g` `$` `x`, compressed points `h,=`, a `Postamble:` and an optional `Post scriptum:`.
  Coordinates are scaled points from the page's top-left corner, y down, at the baseline; 1 bp = 65781.76 sp. How the unit,
  magnification and offsets combine was read from the MIT-licensed reference parser (`synctex_parser.c`, `synctex_scanner_parse`):
  `unit = Unit/65781.76 × Magnification/1000 (× post-scriptum magnification)`, `offset = Offset × Unit/65781.76` unless the post
  scriptum gives one. No code was taken from it.
- pdf.js 6.5.438 `PageViewport` has `viewBox`, `convertToPdfPoint` and `convertToViewportPoint` (its shipped typings).

Not verified locally: a real Tectonic SyncTeX file. No Tectonic is installed on this machine (no `FOLIO_LATEX_TEST_DATA_DIR`),
so the opt-in real test (`LatexRealCompileTests.SyncTeX_of_the_project_maps_lines_to_the_pdf_and_back_including_an_included_chapter`)
did not run here; it runs in CI where `FOLIO_LATEX_REAL_TESTS=1`.

## Decision

- **Reader (Core, `SyncTexReader`, `SyncTexDocument`):** a clean-room C# reader of the documented format, not a port. Gzip is
  detected by its magic bytes. Bounded: 256 MB decompressed, 5 million records, 20 000 inputs, 32 KiB lines; a malformed line is
  skipped, a file over a bound or unreadable is a `Problem` (no SyncTeX for that compile), nothing throws past the reader.
  pdfTeX forms are skipped (Tectonic is XeTeX). A truncated file (no postamble) keeps what was read.
- **Project files only:** an `Input:` name resolves against the root document's folder (`.tex` added when there is no
  extension) and counts only when the file exists under that folder or is one of the compile's dependencies. Bundle classes and
  packages never do, so inverse search cannot open them.
- **Forward search:** the records of the line (glue, kern, math) map to their enclosing line boxes; a line with only a box maps to
  that box; a line that set nothing tries the nearest line below, then above, up to 60 lines. The first page with a match wins;
  at most 64 boxes.
- **Inverse search:** the smallest line box holding the point, refined to its child record just left of the point (the word's
  own line, which differs from the paragraph box's line); else the nearest line box of the project on that page.
- **Gestures:** View > Jump to PDF, Ctrl+Shift+J, also in the palette (`view.showInPdf`). Not Ctrl+Alt+J (other LaTeX editors'
  key): that is AltGr+J, which types a letter on Hungarian layouts. Named "Jump to PDF" because every letter of "Show in PDF" is
  another View item's access key. Inverse search is a **double-click** in the PDF (the gesture ADR 0203 already reported, and
  SumatraPDF's); it needs no modifier key, and a single click stays a click (links).
- **Channel:** host to page `reveal {revision, page, boxes:[{x,y,w,h}]}` (at most 64 boxes, each 0..14 400 pt, validated on
  both sides like every message, ADR 0203). `pointer` now carries points from the page's top-left corner, y down (it was PDF user
  space; nothing consumed it). Same protocol version 1: both sides ship together.
- **Page:** a reveal for the shown revision scrolls the box a third of the way down and highlights it for 1.5 s (no animation
  with reduced motion); for a revision still opening it waits; for any other revision it is dropped.
- **Stale data:** the session reads the SyncTeX file with the PDF (the next compile replaces it) and stamps each input's write
  time and length. When the source may differ from the PDF (unsaved edits in this tab, a changed stamp, a failed newer compile, a
  compile running), the place is still shown and the build bar says "SyncTeX is out of date". A double-click on an older
  revision than the data waits ("the PDF is being updated").

## Consequences

- Jump to PDF uses the caret line the editor page last reported (throttled, ADR 0504): a caret moved a moment ago may not be in
  it yet. A real fix asks the page for its caret on demand; not done here.
- Jump to PDF from a tab uses that tab's own PDF view (which compiles the root): a chapter tab with no PDF view switches to Split
  and compiles the root itself rather than using another tab's view of the same root.
- Not verified in the real app: no window or FlaUI run (machine-load rule for this task). Covered by Core, ViewModels, Vitest and
  Playwright (the page against a real compiled PDF) tests.

## Platforms

- **Logic:** Core (reader, search, channel message), ViewModels (session, command, stale rule), web layer (scroll, highlight,
  point conversion). The WPF shell only forwards messages and shows `SyncStatusText`.
- **Platform services:** none new: file reads and stamps through .NET, the existing PDF view channel.
- **macOS:** same; the PDF view page is plain web code. The gesture follows the port's key mapping.
- **iOS companion (iPhone, iPad):** desktop only (no compile there); the companion shows the PDF without SyncTeX.
- **Data and protocol:** nothing stored. The channel carries numbers only; paths never cross it. Path comparison uses
  `PathIdentity` (case rule of the platform).
- **Web layer:** no WebView2 API beyond the existing message transport; works in WKWebView.
- **Linux (later):** case-sensitive input names resolve as written (`PathIdentity`).

## Alternatives considered

- **Port or bind the reference C parser:** MIT, so allowed, but a native dependency per platform for a format this small; the
  task preferred a clean-room reader.
- **Run the `synctex` command line tool:** not shipped with Tectonic; would be another binary to download and trust.
- **Ctrl+click for inverse search:** needs a modifier and a new page message; double-click was already reported.

## References

- SPEC 5.5; ADR 0201, 0202, 0203, 0504; folio-7kw.5.
- Tectonic V1 CLI: https://github.com/tectonic-typesetting/tectonic/blob/master/docs/src/ref/v1cli.md
- SyncTeX file format: https://github.com/jlaurens/synctex/blob/main/man5/synctex.5 (MIT, `LICENSE` in that repository)
- pdf.js `PageViewport`: `pdfjs-dist@6.5.438/types/src/display/page_viewport.d.ts`
