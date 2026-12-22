# 0630. Export an HTML document: assembled by the host from the buffer and its folder; scripts follow the view, kept only in a sandboxed frame

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** folio-u6y.5 (SPEC 5.8, 5.6)
- **Amends:** [ADR 0600](0600-html-export-assembled-in-the-page.md) ("Markdown only": HTML documents are now exported)

## Context

File > Export > HTML refused HTML documents (ADR 0600). An HTML document renders in the isolated user-content WebView2
(ADR 0400), which has no bridge and must never get one, so the Markdown path (the editor page renders and answers
`export.html`) does not apply. The task asked whether to support it at all and, if so, how to keep the export from being
more capable than the view: the view serves only the document's folder (ADR 0401), refuses dot names and links, follows the
document's remote-content state through the host's public-address fetcher (ADR 0404, 0407), runs scripts only when the
"Disable scripts" choice allows (ADR 0405), and runs everything in a CSP sandbox without modals, popups or top navigation.

## Decision

**Supported.** An HTML document is already one file; a self-contained copy is useful (send a page with its CSS, fonts and
images as one file) and can be made entirely in the host.

- **Where.** `Folio.Core.Export.HtmlDocumentExport.AssembleAsync` (Core, no WebView2). The isolated view takes no part; no
  bridge message or protocol change.
- **Parser.** AngleSharp 1.11.1 (MIT, no dependencies on net10.0), a WHATWG HTML5 parser. The file is the parsed document
  serialized again, not the source bytes: attribute quoting and character references may differ, implied `html`/`head`/`body`
  appear. No regex touches HTML. CSS is rewritten by a small token scanner (`ExportCss`): comments and strings are copied
  as they are, only `url()` tokens and `@import` rules change.
- **Text.** The document text is **Core's buffer**, the same text the view shows (ADR 0402), including unsaved edits; the
  editor's text is confirmed first (`SaveVerifier`, as Save does). The source file is never read or written by the export.
- **Encoding.** The export is a new file: **UTF-8 without BOM** (`HtmlExportFile.Write`, atomic, never over the source). Every
  `<meta charset>` and `<meta http-equiv=content-type>` is removed and `<meta charset="utf-8">` is put first. The view also
  serves the buffer as UTF-8, so text appears as in the view whatever the source's encoding.
- **What is embedded, and from where.** Relative references resolve against the view's own document URL
  (`https://<hash>.folio-user.invalid/<name>`, `UserContentHost`), so they mean what they mean in the view (including `..`
  stopping at the folder). Each is read through `ExportResources`:
  - a file of the folder only through **`UserContentFiles.Resolve`** (the view's resolver: no dot names, no encoded
    separators, no traversal, no symbolic link or junction, 64 MiB) and `UserContentFiles.Read`;
  - a remote file only when the document's remote content is allowed (the tab's bar or `html.allowRemoteContent`, the same
    rule the view uses: `DocumentTabViewModel.HtmlRemoteAllowed`), only for a public web address
    (`UserContentPolicy.IsRemoteWebUri`), only through the host's fetcher (`RemoteContentProxies.Images`: GET, public
    addresses checked and connected by the host, redirects checked hop by hop, ADR 0407), only a 200 answer;
  - nothing else (`file:`, other Folio hosts, other schemes).
  A stylesheet must be `text/css` and a script a JavaScript type, as Chromium applies them under the view's `nosniff`.
  Embedded: `<link rel=stylesheet>` (replaced by `<style>`, `media` kept), `@import` (a `data:text/css` URL, so media, layer
  and supports conditions keep their meaning; cycles and depth over 8 dropped), `url()` in stylesheets, `<style>` and
  `style` attributes (fonts, images), `img`/`source` `src` and `srcset`, `video` `src`/`poster`, `audio`/`track`, `input
  type=image`, legacy `background`, SVG `image`/`feImage`, `link rel=icon`, and (scripts on) `script src`. Each use is
  charged against a 256 MiB cap. A reference that cannot be embedded is removed (`url()` becomes `data:,`) and reported; a
  remote reference while remote content is blocked is removed and counted but not reported (the document's policy, as in
  ADR 0601).
- **Scripts follow the view.**
  - *Scripts off* (the document's "Disable scripts", or the setting): every `script` (HTML and SVG) and `on*` attribute is
    removed, `noscript` is unwrapped (the view shows its content with scripts off), and the CSP has `script-src 'none'`.
  - *Scripts on*: the page keeps its scripts (external ones as `data:text/javascript` URLs, so `defer`/`async`/`module`
    keep their meaning) but is placed in `<iframe sandbox="allow-scripts allow-top-navigation-by-user-activation" srcdoc>`
    filling a small outer page. That is **less** than the view allows, never more: an opaque origin (no storage, cookies or
    access to the outer page), no popups, modals, forms, downloads or script-driven top navigation; a clicked link leaves
    the page (`target="_top"` on non-fragment links), as a click in the view leaves the view. The outer page has no script.
  - Both: `javascript:`/`vbscript:` URLs and `ping` are removed.
- **No network, ever.** The file's CSP (outer page and frame) is `default-src 'none'`, `img-src data: blob:`,
  `font-src data:`, `media-src data: blob:`, `style-src 'unsafe-inline' data:`, `connect-src 'none'`, `worker-src 'none'`,
  `frame-src 'none'`, `object-src 'none'`, `base-uri 'none'`, `form-action 'none'`, plus `referrer no-referrer`. Scripts in
  the export cannot fetch anything, even what the view could fetch with remote content allowed (a browser opening the file
  has no host fetcher, so the only safe network is none).
- **Left out.** `iframe`, `frame`, `frameset`, `object`, `embed`, `applet`, `portal`, `fencedframe` (reported: inlining
  documents recursively, with their own scripts and folder rules, is not done); external SVG `use` references (reported);
  `<base>` (followed when it stays on the document's own host, as the view's `base-uri 'self'` allows, then removed); meta
  refresh, the page's own CSP meta (it would block the `data:` URLs that replace `'self'`), `set-cookie`, `default-style`;
  `<link>` other than stylesheets and icons (preconnect, prefetch, preload, manifest, alternate stylesheets).
- **Untitled documents** export too; nothing of a folder can be embedded and each relative reference is reported.
- **Command.** `file.exportHtml` is enabled for Markdown and HTML tabs (`CanExportHtml`). The suggested name of an HTML
  document's export is `<name>-export.html` (its own name would be the source, which is refused). Omissions are shown after
  the file is written ("N files, frames or objects the page refers to are not included", up to 10 lines).
- **Wiring.** `AppViewModel.AttachHtmlDocumentRemoteFetcher` (WPF passes `RemoteContentProxies.Images.FetchAsync`);
  `WindowViewModel` gives each tab `HtmlDocumentExportLocator` (the `html.*` settings now and the fetcher). The view
  (`HtmlPreviewSession`) and the export use the same two rules (`HtmlScriptsEnabled`, `HtmlRemoteAllowed`).

## Consequences

- Exporting an HTML document never involves the isolated view or its WebView2; the bridge is unchanged.
- Pages that need their scripts to fetch data (`fetch('data.json')`), load modules by `import`, use storage or cookies, or
  build image URLs at run time do not work in the export (the CSP and the opaque origin stop them; nothing is requested).
  Their static content and styles do.
- URLs written as bare strings in CSS `image-set()`/`src()` are not embedded (the CSP stops them loading; nothing is
  requested). A `srcdoc` document is never in quirks mode, so a scripted page without a doctype may lay out slightly
  differently in its export than in the view.
- **Print/PDF of HTML documents (folio-hgo)** could print the scripts-off output of this assembler in the existing hidden,
  locked-down print view (ADR 0611); that is a small wiring change but not one line (the printer seam takes an
  `HtmlExportDocument` and the commands are Markdown-only), so it is left to folio-hgo.

## Tests

- Core `HtmlDocumentExportTests` (35 cases: the fixture export equals the files the browser test loads; stylesheet, import,
  font and image inlining; images, `srcset`, style attributes, media, SVG; traversal, encoded traversal, backslashes and dot
  names; other schemes and Folio hosts; a real junction; type rules; `<base>`; import cycles; untitled; remote blocked, allowed,
  private and local addresses never reaching the fetcher, failures; scripts off and on; frames; head; UTF-8 from the buffer,
  the source never written) and `ExportCssTests` (26: the scanner and `srcset`).
- ViewModels `HtmlDocumentExportTests` (13): command enabled, no page needed, buffer with unsaved edits, scripts and remote
  state follow the tab, the app's fetcher, omissions, refusals.
- Playwright `htmlDocumentExport.spec.ts` (2): both exports of `fixtures/html/export-site` loaded with every request aborted:
  CSS and its import apply, every image and CSS background decodes, the font loads from `data:`, zero requests, no console
  error; scripts off: no script, noscript shown; scripts on: the scripts run inside the frame, whose origin is opaque.
- FlaUI `Folio.UiTests.ExportHtmlDocumentTests` (compiles; not run by this task: the window tests belonged to another agent).

## Alternatives considered

- **Keep refusing HTML documents.** Simple, but a self-contained copy of a page is a real need and the host can make it
  safely.
- **Ask the isolated view to serialize its DOM.** Would capture script-modified state, but needs a channel out of the
  isolated view (a bridge or host objects), which ADR 0400 forbids, and would export whatever a hostile script wrote.
- **Always strip scripts.** Safest, but loses the content of script-drawn pages that the user chose to run; the sandboxed
  frame keeps them while giving them less than the view does.
- **Keep scripts in the top-level document.** A browser opening the file would give them modals, popups, script navigation
  and storage the view denies: more capable than the view.
- **Turn `<link rel=stylesheet>` into a `data:` link.** Keeps every link semantic but makes the CSS unreadable; `<style>`
  with `media` was chosen, and `data:` is used only for `@import`.

## References

- SPEC 5.6, 5.8; ADR 0400, 0401, 0402, 0404, 0405, 0407, 0600, 0601, 0602, 0611, 0612.
- AngleSharp: https://github.com/AngleSharp/AngleSharp (`HtmlParserOptions.IsScripting`).
- HTML: `srcset` parsing, `iframe` `sandbox` and `srcdoc`; CSS Syntax 3 (`url()` tokens, escapes).

## Addendum 2026-12-21 (folio-yzu.5): the type must fit the element

An embedded file must have a type that fits what names it: images for `img`, `picture`, `poster`, `background`, icons, `input type=image`
and SVG images; audio or video for `audio`, `video` and their `source`; `text/vtt` for `track`; an image or a font for `url()` in CSS;
as before, a stylesheet or a script for those. Any other file is left out and listed in the message about omissions. The type of a local file is its
extension's, as in the view and in the Markdown export (which also goes by the extension, not by the content). A remote file goes by the server's
type, or by its name when the server sends none. The view's table gained the missing media and text-track types.

**Platforms:** Core only; the same everywhere.
