# 0622. Copy as Rich Text: images as file URLs in the HTML and embedded pictures in the RTF, decided by the host

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.3
- **Amended by:** [ADR 0621 amendment](0621-copy-as-rich-text-math-diagrams-charts-as-source.md) (folio-u6y.6): pictures of
  formulas and diagrams, which have no file to link, go in the HTML as size-capped `data:` URLs. Document images are unchanged.

## Context

Images in the preview are served from the virtual host `doc-<hash>.folio.invalid` (ADR 0233) or, when allowed, loaded
from the web through the host's proxy. No program the user pastes into can load the virtual host. The export embeds
images as `data:` URLs (ADR 0601), but a clipboard holding every image in base64 is large, and Word's handling of `data:`
images in pasted HTML is not dependable. RTF can carry PNG and JPEG bytes (`\pngblip`, `\jpegblip`), which a WPF
RichTextBox reads (checked in this task).

## Decision

- The page tokenizes images exactly as for the export (`prepareContent`, `folio-export-image-<nonce>-<n>`) and lists
  `{token, url, alt, width, height}` (the size the preview drew). The RTF writer puts `{\*\folioimage <token>}` where a
  picture goes. Inline `data:` images stay in the HTML as they are and get their alt text in the RTF.
- The host (`Folio.Core.Export.RichClipboard`) decides each image again under the policy the page was last given, never
  on the page's word:
  - **Document folder images**, only through `DocumentFolderFiles.Resolve` (containment, image types, size cap, no
    reparse points): in the HTML, the file's `file:///` URL (Word and Outlook are expected to read local files when pasting; not verified, folio-u6y.7); in the RTF,
    the file's bytes when it is PNG or JPEG, sized from the preview's drawn size (else the image's pixels) at 15 twips per
    pixel, never wider than 6.5 in, with a 32 MB budget per copy; other formats (SVG, GIF, WebP) get the alt text in RTF.
  - **Remote images**, only when remote content is allowed for the document: the https URL stays in the HTML (the
    program pasting loads it, as after a browser copy); nothing is fetched, the RTF gets the alt text.
  - **Anything else** (outside the folder, missing, another document's host, `file:`, a malformed, repeated or unlisted
    token, a token not exactly once as an `src`): the whole `<img>` becomes `[alt]` text. Every token left over is removed
    from both forms.
- Unresolved images are logged with their reason; the copy is not refused.

## Consequences

- The clipboard stays small and carries real pictures for programs that read RTF.
- A pasted HTML image is a link to the user's own file: if the file moves before the paste is saved, Word shows a broken
  image. Pasting into a mail sent to someone else relies on the mail program embedding local images (not verified for Outlook, folio-u6y.7).
- The `file:` URL tells the receiving program where the document's folder is, like a browser copy from a local page.

## Alternatives rejected

- `data:` URLs in the HTML: large clipboard payloads, uncertain Word support.
- Fetching remote images for the RTF: a network request on copy, outside the preview's proxy rules for no clear gain.
- Trusting the page's URLs: a compromised page could name any file on disk.

## Amendment (2026-12-21, folio-927.11): every use of a picture counts

The 32 MB limit for pictures in the RTF counted a picture once although RTF has to repeat it at every place. Now each use counts; uses
that no longer fit get the alt text and a line in the log, like other pictures past the limit. The HTML form has links and is not
affected. A file that RTF cannot show (SVG, GIF, WebP) no longer uses up the limit.
