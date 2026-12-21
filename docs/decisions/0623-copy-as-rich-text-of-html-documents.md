# 0623. Copy as Rich Text of HTML documents: the host reads the isolated view's selection with a fixed script and cleans it itself

- **Status:** Accepted (revisit)
- **Date:** 2026-12-18
- **Task:** folio-u6y.8 (owner answer q56, 2026-12-18)
- **Amends:** [ADR 0620](0620-copy-as-rich-text-flow-and-clipboard-formats.md) (the command now also runs for HTML tabs, and Ctrl+C in
  the isolated HTML view is Folio's copy)

## Context

ADR 0620 copies from the Markdown preview: the app page extracts and cleans, the host resolves images. An HTML document is shown
in the isolated user-content WebView2 (ADR 0400), which has no bridge, no host objects and no web messages, and may run the
page's scripts (ADR 0405). The browser's own copy there writes the page's raw markup as HTML Format: scripts' output, `on*`
attributes, styles with remote `url()`, remote images, links of any scheme. The owner chose (q56) a sanitized copy matching
Markdown's (no scripts, handlers or remote content; HTML Format, RTF and plain text), the bridge never exposed to user HTML.

Checked in the WebView2 docs (1.0.4370.26): `ExecuteScriptAsync` runs in the top-level document's own world and has no option
for an isolated world; it runs even when `IsScriptEnabled` is false. `CallDevToolsProtocolMethodAsync` runs any DevTools method;
the DevTools protocol's `Page.createIsolatedWorld {frameId, worldName, grantUniveralAccess}` returns an `executionContextId`, and
`Runtime.evaluate {expression, contextId, returnByValue}` runs in it. The print view already runs `Runtime.evaluate` with the
user-content lockdown (scripts and DevTools off, ADR 0611), so the DevTools methods work with that lockdown. Not verified: that
`Page.createIsolatedWorld` works when the page's scripts are off (no window tests on this machine; the CI test below covers it).

## Decision

- **Reading (host pulls; the page gets nothing).** The view runs one constant script, `UserContentScripts.ReadSelection`, in a
  **fresh isolated world** for each copy (`Page.getFrameTree`, `Page.createIsolatedWorld` named `folio-copy` without universal
  access, `Runtime.evaluate` with `returnByValue`). Its answer is `{kind: none | field | selection | tooLarge}`: a text field's
  selected text (never a password field), or each selected range cloned and wrapped in shallow copies of its ancestors up to
  `body`, serialized with `innerHTML`, at most 8 million characters. If the browser refuses the isolated world, the same script
  runs through `ExecuteScriptAsync` in the page's world (logged as "page world"). No text from the document or the page is put
  into any script or protocol message: the script is a constant, the frame and context ids are written as JSON values.
- **Isolation argument.** The page gains no capability: there is still no bridge, host object, web message or host-callable
  function, and nothing it does can start a read (the host reads only on the user's Ctrl+C, Ctrl+Insert, menu Copy or the
  command). In the isolated world the page's scripts cannot replace `getSelection`, `cloneContents` or `innerHTML`; in the
  fallback world they can, but that only changes what is copied of the user's own document, which the page could change anyway.
  Either way the answer is **untrusted input**: it may be forged, and it is cleaned on the host. Cloning can run a page's custom
  element constructors in the page's world: that is the page's own code, which already runs.
- **Cleaning (Core, `HtmlSelectionCleaner`).** AngleSharp parses the answer as a body fragment. Dropped with their content:
  `script`, `style`, `template`, `iframe`/`frame`/`object`/`embed`, `link`, `meta` (refresh), `base`, `title`, form controls (a
  checkbox becomes ☑/☐), media, `canvas`, `svg` (and any script in it), elements with `hidden`, `noscript` when the view runs
  scripts, comments (they could imitate CF_HTML markers). Kept: the Markdown copy's vocabulary of text elements; any other element
  is replaced by its content; `math` becomes its text. Attributes: the Markdown copy's allowlist (`href`, `src`, `alt`, `title`,
  sizes, spans, list numbering); `style`, `class`, `id`, `on*`, `srcset` and the rest go, so no CSS (and no `url()`) travels;
  Folio writes the few meaningful inline styles itself. Links: only absolute `http`, `https`, `mailto` without user info, control
  characters or spaces; others become their text. Images: resolved against the document's own address (never the page's
  `<base>`); each gets a token; inline raster `data:image/png|jpeg|gif|webp` stays; anything else becomes the alt text. The RTF
  and plain text are written on the host by ports of the page's writers (`HtmlClipboardRtf`, `HtmlClipboardText`, same output).
- **Images (as ADR 0622).** `RichClipboard.BuildAsync` decides each token with `RichClipboardSources.UserContent`: a folder image
  only through the HTML view's resolver (`UserContentFiles.Resolve`: containment, no dot names, no reparse points) and only when
  its type is an image; a remote image only when the document allows remote content, as a URL the pasting program may load;
  nothing is fetched. CF_HTML, RTF pictures and text are then exactly Markdown's.
- **Native copy: routed.** Ctrl+C and Ctrl+Insert in the HTML view are taken (`HtmlViewKeys`, once per press) and run Folio's
  copy; the context menu's Copy item is replaced by Folio's own "Copy" (and removed if that item cannot be made). In a text field
  the copy is the selected text as plain text, as a browser does. Nothing selected: the clipboard is left alone without a dialog
  (the command from the menu or palette still says "Nothing to copy"). Cut and paste stay the browser's (they act on the page's
  own fields). The command keeps its id `markdown.copyRichText` and name; it is enabled for Markdown and HTML tabs.

## Consequences

- No new bridge message, no web layer change, no new permission or WebView2. Pasted content from an HTML page never carries
  script, handlers, frames, forms, remote styles or remote fetches; local images paste as in Markdown.
- A page's own Ctrl+C handlers and `copy` event listeners no longer run in Folio's view (the key never reaches the page). Pages
  that copy with a button (`navigator.clipboard`) are not affected.
- Text hidden only by CSS (`display: none` from a stylesheet) is copied; only the `hidden` attribute is seen by the cleaner.
- Selections inside an `iframe` or a closed shadow root are not reached (as the outline, ADR 0533). Cut in a `contenteditable`
  region is still the browser's.
- The copy is asynchronous; the view's answer is awaited at most 10 s, the isolated evaluation at most 5 s.

## Platforms

- **Logic:** Core (`HtmlSelectionCleaner`, `HtmlClipboardRtf`, `HtmlClipboardText`, `RichClipboard`, the constant script in
  `UserContentScripts`) and ViewModels (`HtmlPreviewSession.CopyRichSelectionAsync`, `IHtmlViewSelection`); the WPF view only
  runs the script and routes the keys and menu item.
- **Platform services:** the clipboard through `IClipboard` (Win32 today, ADR 0812); the script runner through
  `IHtmlViewSelection` (WebView2 DevTools isolated world today).
- **macOS:** `WKWebView.evaluateJavaScript(_:in:in:completionHandler:)` with a `WKContentWorld` made for Folio (an isolated world
  is a first-class API there, so the page-world fallback is not needed); `NSPasteboard` with `public.html` and `public.rtf`
  (no CF_HTML header: the fragment alone). The cleaner and writers are unchanged.
- **iOS companion (iPhone, iPad):** desktop only for now; if the companion shows HTML documents it uses the same content-world
  call and `UIPasteboard`.
- **Data and protocol:** nothing stored, no protocol change. The script's answer is JSON with a fixed shape, OS-neutral.
- **Web layer:** not involved (the isolated view loads the user's page, not Folio's web layer).
- **Linux (later):** WebKitGTK `webkit_web_view_evaluate_javascript` with a world name; same cleaner.

## Alternatives considered

- **Trigger the browser's copy, read CF_HTML back, sanitize, rewrite the clipboard:** the user's clipboard would hold the raw
  page markup for a moment (other programs and clipboard history see it), and the read-back races other clipboard users.
- **Run the page's own `copy` event and let it set data:** gives the page a say in what Folio places; refused.
- **Ship the Markdown page's cleaner (TypeScript) into the isolated view:** puts Folio code into user content and still needs
  the host to distrust its answer; the host-side cleaner is needed anyway.
- **Keep the browser's Ctrl+C and add only the menu command:** q56 favours keeping remote links and scripts out of pasted
  content; routing is needed for that to hold for the usual gesture.

## Tests

- Core `HtmlSelectionCleanerTests` (54 cases): script, `on*`, `javascript:`/`vbscript:`/`data:`/`file:` and relative links,
  remote `img`/`srcset`/CSS `url()` in `style` attributes and elements, `iframe`/`frame`/`object`/`embed`, forms and controls,
  `base href`, `meta refresh`, `link`, SVG with script and links, `template`, media, comments imitating CF_HTML markers,
  `hidden`, custom elements, MathML, `noscript` with scripts on and off; RTF escaping and group balance; plain text; image tokens
  resolved with the HTML view's rules (outside, dot folder, non-image, other host, remote blocked and allowed); CF_HTML offsets;
  the view's answer shapes and size limit; the script constant.
- ViewModels `HtmlCopyRichTextTests` (10): the full path to the clipboard seam, field copy, quiet and told "nothing selected",
  forged and too-large answers, Raw view, no view, busy clipboard, command enabled for HTML and not LaTeX or CSV.
- App.Wpf `HtmlViewCopyTests` (5, window-free): the DevTools messages and answers, the menu item replacement, Ctrl+C/Ctrl+Insert.
- App.Wpf `RichClipboardPasteTests.A_rich_text_box_pastes_a_cleaned_html_document_selection`: real clipboard and RichTextBox;
  written for CI and owner runs, **not run here** (it replaces the clipboard).

## Not verified

- The isolated-world read through a real WebView2, with scripts on and off, and the fallback (no window or WebView2 test was run
  on this machine; a follow-up FlaUI test with a real selection needs input, ADR 0072).
- Pasting into Word and Outlook (as ADR 0620, folio-u6y.7).

## References

- SPEC 5.6, 5.8; ADR 0400, 0401, 0405, 0533, 0601, 0611, 0620 to 0622, 0812, 0842; Beads folio-u6y.8, q56.
- WebView2 `CoreWebView2.ExecuteScriptAsync`, `CoreWebView2Settings.IsScriptEnabled`, `CallDevToolsProtocolMethodAsync`,
  `CoreWebView2Environment.CreateContextMenuItem` (learn.microsoft.com, WebView2 1.0.4370.26).
- Chrome DevTools Protocol `Page.createIsolatedWorld`, `Runtime.evaluate` (chromedevtools.github.io/devtools-protocol).
- Apple `WKWebView.evaluateJavaScript(_:in:in:completionHandler:)`, `WKContentWorld` (named from the WebKit API; not
  re-checked in this task).

## Addendum (2026-12-21, folio-yzu.2): the depth of a selection is set by Folio

The cleaner and the RTF and plain-text writers walk the selection's tree recursively. AngleSharp's parser already limits a tree to 512
levels; the cleaner now sets the limit itself (`HtmlSelectionCleaner.MaximumDepth`, 256), so it does not rest on a library default.
Deeper elements become siblings of the last one kept: the text is all there, only structure beyond 256 levels is flattened.
**Platforms:** Core only, the same everywhere.
