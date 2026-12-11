# 0600. HTML export: assembled in the page by a separate off-screen render, returned through a new `export.html` request

- **Status:** Accepted (revisit); amended 2026-12-11 by [ADR 0630](0630-export-an-html-document-assembled-by-the-host.md): HTML documents are exported too, assembled by the host
- **Date:** 2026-12-10
- **Task:** folio-u6y.2 (SPEC 5.8)

## Context

SPEC 5.8 asks for "Export to self-contained HTML (CSS inlined, Mermaid/Vega as inline SVG, images as data URIs)". The
rendered Markdown exists only in the editor page: the render worker builds sanitized blocks, the page builds the DOM
(DOMPurify on every block) and its block host draws KaTeX, Shiki, Mermaid, Vega and maps. The host has no DOM and no
renderers. So the page must assemble the file; the questions are what it renders from, how the file reaches the host,
and who writes it.

Options considered:

1. **Serialize the live preview.** Cheap, but the preview exists only in Rendered or Split mode and only after it was
   shown; a Raw tab has none. It also carries page state (code toolbars, hidden sources, source-line attributes, error
   markers) and would be disturbed by a cleanup.
2. **Render again off screen in the page** with a fresh worker and a fresh block host, then clean the copy. Works in
   every mode, never touches the live preview, costs one extra render per export.
3. **Render in the host** (a headless browser, or porting the renderers). Not possible without another engine.

## Decision

- **Option 2.** `HtmlExporter` (`src/Folio.Web/src/export/exporter.ts`) takes the document's text from the Monaco model
  (`EditorSession.exportSnapshot`), renders it with a new `RenderBackend` (its own worker, disposed after) under the
  document's current content policy, mounts the blocks with `patchBlocks` (the same DOMPurify path as the preview) in a
  hidden stage (`aria-hidden`, `inert`, off screen, 980 px wide like the preview's column) and runs a new
  `AsyncBlockHost` with the page's renderers (math fonts, Mermaid, Vega, maps; not the code toolbar). The result is
  imported into an inert document (no browsing context, so nothing it refers to is fetched) and cleaned by
  `prepareContent` (`assemble.ts`). Exports run one at a time.
- **Markdown only** in this version. HTML documents (already a file) and CSV are refused with `forbidden`; documents
  larger than the preview threshold are refused too (the preview would not render them either).
- **One new bridge request**, `export.html` (H->W, M6, timeout 120 s): `{docId}` -> `{html, images:[{token,url}],
  version, blockErrors}`. A large `html` is chunked by the existing transfer mechanism (ARCHITECTURE 6.5). Errors:
  `not_found`, `forbidden`, `internal`. Image bytes never cross the bridge (ADR 0601).
- **The host writes the file.** `DocumentTabViewModel.ExportHtmlAsync` asks for a path through the shell's save-dialog
  seam (title "Export to HTML", `<name>.html`, the document's folder), asks the page through
  `BridgeSession.ExportHtmlAsync`, embeds the images (Core `HtmlExportImages`) and writes through Core `HtmlExportFile`:
  UTF-8 without BOM, atomic (temp file + replace via `AtomicFile`), refused when the target is the source document (same
  path in any case, or the same file through a hard link). The document itself is never written and stays clean.
- **Command:** `file.exportHtml` "Export to HTML..." (File category, no default gesture), menu File > Export > HTML...
- **Messages.** A failure shows an error and writes nothing. Missing images or blocks drawn as error boxes do not stop
  the export: the file is written and a message lists them ("Exported ... with omissions"). That message uses
  `IDialogService.ShowErrorAsync`, the only acknowledgement dialog the seam has; a separate informational dialog was not
  added to keep the shell change small (revisit with the notification work).

## Consequences

- Works for a tab in Raw mode, and the live preview, its scroll position and its state are untouched.
- An export costs a full second render; for documents near the threshold this is seconds. No progress UI yet.
- The bridge gained one message, the `Milestone` enum gained `M6`, and three records (`ExportHtmlPayload`, `ExportImage`,
  `ExportHtmlResult`); golden files `export.html.request.json` / `.response.json`.

## Not verified

- Not run in the real WebView2 app by this task (window tests belonged to another agent): the FlaUI test
  `Folio.UiTests.ExportHtmlTests` compiles and must be run at merge. Verified in Edge through Playwright against the fake
  host, and in .NET with a scripted page.
