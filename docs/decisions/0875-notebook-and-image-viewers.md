# 0875. Read-only viewers for Jupyter notebooks and images

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Tasks:** folio-d64.9
- **Builds on:** [ADR 0230](0230-preview-sanitization-in-the-worker-and-the-page.md), [ADR 0234](0234-remote-content-bar-setting-and-network-enforcement.md),
  [ADR 0260](0260-async-block-seam-and-scoped-sanitization.md), [ADR 0874](0874-live-log-view.md) (the newest added format),
  [ADR 0838](0838-per-tab-watch-mode.md), [ADR 0872](0872-hold-updates-while-reading.md), [ADR 0343](0343-per-document-change-state-machine.md),
  [ADR 0839](0839-text-and-config-file-associations.md)

## Context

Agents write notebooks and pictures. A notebook opened as a wall of JSON, and an image was refused as a binary file. Everything in these
files is untrusted, and both are often seen while they are being written.

## Decision

### Notebooks (`.ipynb`)

1. **Format.** `FormatKind.Notebook`, language `ipynb`, with the views and commands of CSV. Raw is the JSON as it is, editable as any text.
   The rendered view is read-only. Above `largeFile.previewThresholdBytes` it opens in Raw, as every rendered format.
2. **The Markdown pipeline draws it.** The render worker turns each cell into one block. A Markdown cell goes through the same parser,
   sanitizer, URL policy, KaTeX, Shiki and diagram steps as a Markdown document, and the page checks the result a second time as it does
   there. No element, attribute, class or origin is added to what those checks allow; the cells are styled by `data-folio-nb`, which a
   document's own HTML cannot set (the worker drops `data-*`).
3. **Nothing in a notebook runs.** JavaScript outputs and widgets are never drawn, and the page says for each output what was left out. HTML
   outputs go through the sanitizer with the remote-content rules of the document. SVG outputs are shown by `<img>` with a `data:` address,
   where a browser runs no script and loads nothing.
4. **One output, one form:** the first of HTML, Markdown, LaTeX, SVG, PNG, JPEG, GIF, WebP, JSON, plain text that shows something. JSON is
   shown from the file's own characters, so big numbers stay. Terminal codes are left out as in logs; a line rewritten with a carriage
   return shows its last state.
5. **Attachments** of a cell are shown when they are PNG, JPEG, GIF, WebP or SVG images.
6. **Limits, each said in the page:** the first 200 lines (20,000 characters) of a text output are shown, up to 2,000 more lines behind
   "Show more", the rest only in Raw; 100 outputs in a cell; 500,000 characters of HTML; 2 MB of SVG; pictures up to 25 million pixels.
7. **Live.** A cell is a block, so a change draws only the changed cells. The place in a cell that is drawn again is kept by the cell's `id`
   (nbformat 4.5) or its position, then by the part of the cell and the distance to it; opened "Show more" parts stay open.
8. **A file that cannot be read** (half written, not JSON, no cells) keeps the last good view with a notice above it. When there is none, the
   notice stands alone. `render.report` tells an agent about it.
9. **Versions.** nbformat 4 fully and 3 (worksheets, `pyout`, `pyerr`, heading cells). Newer ones are drawn as 4, with a note.
10. **Follow Changes opens notebooks:** they are documents an agent works on, unlike logs. No outline, export, print or comments from the
    rendered view: those read Markdown source positions, which a JSON file does not have.

### Images

11. **A raster image is a document without text.** `.png`, `.jpg`, `.jpeg`, `.gif` and `.webp` are `FormatKind.Image`, with Rendered as the
    only view. The document model stays: `DocumentCodec.Decode` answers these extensions with an **empty, read-only `TextDocument`** whose
    new `ReadOnlyReason.NotText` says why and whose `Image` holds format, size in pixels and whether the file is complete. The bytes are
    never decoded as text. This is the smallest safe change because the existing rules for a read-only document then hold: `Encode` throws,
    so no path can write the file, and Save, Save As, autosave, encoding, line endings, Replace and hot exit are off already. Revert stays:
    it reads the file again. Commands that only read text (Find, Compare, Copy, the change marks, Git changes, comments) are switched off for
    `IsText == false`. Local history does not record images. The **extension** decides that a file is a picture, never a guess from its bytes;
    the bytes then say which format it is. Save As of a text document to one of these extensions is refused, because the file would open as a
    broken picture from then on.
12. **Change detection stays the one of ADR 0343.** For two `NotText` documents `DiskComparison` compares the hash. So Live reloads, Monitored
    and Hold Updates tell and wait, and Static does nothing, as for text. The notices about a picture offer no Compare, and for a deleted one only
    Close: Folio has no copy it could save.
13. **The host reads the header, the page shows the picture.** Core reads the size in pixels from the file's first bytes, without decoding.
    The host sends `image.show` (address, sizes, or the reason why there is no address); the page loads the picture from the document-folder origin that Markdown images
    use (ADR 0233), which serves images only. The address ends in the file's hash, so a rewritten file is loaded again and an unchanged one is not. The page
    accepts only addresses in the open document's own folder.
14. **Bounds.** Above **100 million pixels** or 64 MB the picture is not loaded and the page says so, with both numbers. 100 million pixels are
    about 400 MB decoded; a decompression bomb needs only a few kilobytes on disk. A file whose size cannot be read is not loaded either.
    The page checks the size again after the browser read the header and before it decodes, because the file may have been written since.
15. **Half-written.** A file whose end is missing keeps the last good picture, with a note. The new picture replaces the old one only after it
    was decoded.
16. **The view:** pixels, file size, Fit and Actual size, zoom, mid-grey squares behind transparent parts, the same in every theme. Fit only makes
    a picture smaller. The zoom is the tab's own (ADR 0734), counted from the zoom Ctrl+0 returns to, so a zoom set in Settings does not change
    what "100%" means here.
17. **SVG stays text** (`FormatKind.Svg`, XML colouring, all views, editable). The rendered view is the image view with the text of the editor as a
    `data:` address in `<img>`: no script runs and nothing is loaded, also no linked pictures or fonts. A `blob:` address would work too, but the
    browser can open one as a page of Folio's own origin. Text that is not well-formed keeps
    the last good picture.
18. **Follow Changes never opens images**, SVG included: a plot written by a script would take the tab away from what is read.

### All

19. **No Windows file associations.** ADR 0839 lists its extensions one by one, and names `.svg` as one not to register. No new setting and no
    dependency.
20. **Code files need no viewer.** The editor already colours them. Extensions whose grammar Folio's Monaco package has (Go, Rust, Java, C, C++ and
    others) are added to the table in `FormatInfo`. Follow Changes therefore opens these too, as it did for the code files Folio already knew.

## Consequences

- The display commands and `folio mcp` open notebooks and images and report `notebook`, `image` or `svg`.
- "Supported files only" in the folder tree shows all of them.
- The notebook view is a second reader of `.ipynb` beside Jupyter's; colours and sizes differ from it.
- An SVG that depends on linked files or web fonts looks different than in a browser.
- An image in a restored tab whose file is gone cannot be shown, because Folio keeps no copy of it.
- The picture is loaded from the file, not from a copy in memory. When the page itself is loaded again (after a crash of the web view) while the tab
  is on hold, it shows the file as it is then, not the version that was held.

## Platforms

- **Logic:** notebooks in the web layer (`src/Folio.Web/src/notebook/`); the image header reader, the document rule and the bounds in Core;
  formats and commands in ViewModels.
- **Platform services:** the document-folder origin (`IResourceHost` of the port plan), as for images in Markdown.
- **macOS:** same; WKWebView needs a scheme handler for that origin anyway.
- **iOS companion (iPhone, iPad):** notebooks work from their text. 25 and 100 million pixels are too much for a phone: lower both there.
- **Data and protocol:** nothing stored. New bridge event `image.show`; new values of `format` in the display protocol.
- **Web layer:** no WebView2-specific API. `img.decode()` and `image-rendering: pixelated` are in Safari.
- **Linux (later):** same.

## Alternatives considered

- **A separate document type for images** beside `TextDocument`: the cleaner model, but tabs, session, change monitor, window and bridge all hold
  a `TextDocument`; every one of them would change for a view that needs none of it.
- **Decoding with the shell (WPF imaging):** a second decoder for untrusted data in the host process, and not portable.
- **HTML outputs in the isolated HTML view:** would allow scripts, which Folio must not run here, and one view per output.
- **nbconvert or a notebook library:** needs Python, or a dependency with its own sanitizer.

## References

- SPEC 3, 4, 5.3, 5.6, 5.10; folio-d64.9.
- nbformat: https://nbformat.readthedocs.io/en/latest/format_description.html
