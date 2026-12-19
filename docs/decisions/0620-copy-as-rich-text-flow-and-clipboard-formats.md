# 0620. Copy as Rich Text: the page extracts and cleans, the host resolves images and writes CF_HTML, RTF and text

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.3
- **Amended by:** [ADR 0623](0623-copy-as-rich-text-of-html-documents.md) (folio-u6y.8): the command also runs for HTML tabs; the
  host reads the isolated view's selection with a fixed script and cleans it in Core; Ctrl+C there is Folio's copy.

## Context

SPEC 5.8 asks that copying from the rendered Markdown view put rich text on the clipboard, pasting into Word, Outlook or
a WPF RichTextBox with headings, lists, tables, links, code and images kept. A browser copy in WebView2 would place the
live DOM as HTML: app UI (the code toolbar), classes, `data-folio-*` attributes, KaTeX/SVG markup, and image URLs on the
`doc-<hash>.folio.invalid` host that no other program can load. The page cannot read the document folder or the system
clipboard in a way the host controls. A WPF RichTextBox does not read HTML at all: `TextEditorCopyPaste` pastes XAML, RTF
and text only (checked in the WPF source through Context7, `/dotnet/wpf`).

## Decision

- **Gestures.** In the rendered view (`article.folio-markdown`) the page handles the `copy` event when both ends of the
  selection are in the article: it calls `preventDefault`, sets `text/plain` on the event (so a copy is never empty even
  if the host fails) and emits `command.invoke` with `markdown.copyRichText`. The preview has its own context menu (the
  WebView2 default context menu is off in app pages outside Debug, ADR 0090) with Copy and Select All; Copy does the same as Ctrl+C. Copies
  in Monaco or anywhere else are untouched.
- **Command.** `markdown.copyRichText` ("Copy as Rich Text", Markdown category, no gesture of its own; File menu and
  palette) runs `DocumentTabViewModel.CopyRichTextAsync`, enabled for Markdown tabs.
- **Bridge.** One new additive H->W request, `clipboard.richSelection` (`{docId}` -> `{empty, html, text, rtf,
  images:[{token, url, alt, width?, height?}]}`, M6, 30 s timeout, large answers are transfers). With no selection in the
  preview the answer is `empty: true`; another document is `not_found`.
- **Page.** `src/Folio.Web/src/clipboard/`: `extractSelection` clones the selected range clamped to the article, wrapped
  in its ancestors (a selection inside a list item stays a list item, inside a cell stays a table), into an inert
  document; `cleanSelection` replaces math and diagram blocks by their source (ADR 0621), then runs the export's
  `prepareContent` (no script, no handlers, no app UI, image tokens, ADR 0601), then a clipboard pass: attribute
  allowlist (`href` http/https/mailto only, `src`, `alt`, `width`, `height`, `colspan`, `rowspan`, `start`, inline
  `style` that the writer itself sets), Shiki colours as inline `color:`, task boxes as ☑/☐, comments, SVG, MathML and
  form controls removed. `toRtf` and `toPlainText` write the other two forms from the cleaned tree.
- **Host.** `BridgeSession.CopyRichSelectionAsync` asks the page, then Core `RichClipboard.BuildAsync` resolves the images
  (ADR 0622) and `CfHtml.Build` writes the "HTML Format" block: `Version:0.9`, ten-digit zero-padded `StartHTML`,
  `EndHTML`, `StartFragment`, `EndFragment` as UTF-8 byte offsets, `SourceURL` (the document's `file:` URL), the fragment
  between `<!--StartFragment-->` and `<!--EndFragment-->` in a minimal `<html>` with `<meta charset="utf-8">`; a fragment
  containing a marker comment is refused. Text gets CRLF line ends.
- **Clipboard seam.** `IClipboard.SetRichTextAsync(ClipboardRichText(CfHtml bytes, Rtf?, Text))`. WPF `WpfClipboard` puts
  one `DataObject` with "HTML Format" (a `MemoryStream` of the exact bytes, so WPF does not re-encode), "Rich Text Format"
  and Unicode text, `SetDataObject(..., copy: true)`; a held clipboard becomes `IOException`. *(Amended by ADR 0812,
  folio-264: the same three formats with the same content are now placed through Win32 with a bounded async retry, and a held
  clipboard becomes `ClipboardUnavailableException`, still an `IOException`.)*
- **Feedback.** Nothing selected: "Nothing to copy" dialog, clipboard unchanged. Page or clipboard failure: an error
  dialog, clipboard unchanged (the page's synchronous `text/plain` from Ctrl+C remains). Missing images are logged, not
  shown: the copy still succeeds with their alt text.

## Consequences

- One code path for three gestures; the host decides what leaves the app, as for the export.
- The copy is asynchronous: for a moment after Ctrl+C the clipboard holds the plain text only.
- The document is never written.

## Alternatives rejected

- Let WebView2 copy natively: leaks app markup and unloadable image URLs; cannot add RTF.
- Write the clipboard from the page (`navigator.clipboard.write` with `text/html`): Chromium sanitizes and re-wraps the
  HTML, offers no RTF, and images on the virtual host would still be unloadable elsewhere.
- Only HTML: a RichTextBox and WordPad would paste plain text.

## Not verified

- Word and Outlook pastes were not tried (no Office automation in this task): folio-u6y.7.
- Selecting rendered text in the real app is not driven by FlaUI (no input is sent, ADR 0072); the FlaUI smoke test covers
  the command with nothing selected (folio-u6y.7).
