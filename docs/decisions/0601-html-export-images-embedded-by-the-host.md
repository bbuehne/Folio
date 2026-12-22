# 0601. HTML export images: page tokens, embedded by the host under the preview's own rules

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-u6y.2

## Context

An exported file must hold its images as `data:` URLs. The page cannot read the document's folder (it only sees images
through the web host's request filter, ADR 0233) and must not fetch remote content itself (ADR 0407). Sending image bytes
from host to page and back would double large payloads over the bridge and would let the page choose which bytes end up in
a file the user shares.

## Decision

- **Tokens.** The page replaces the `src` of each image the preview would load (`isLoadableImageSrc` under the current
  policy: the document folder host, or remote https/http when allowed) with `folio-export-image-<nonce>-<n>`, a 32-hex
  random nonce per export, and lists `{token, url}`. `data:` images in the document stay as they are. An image the policy
  would not load loses its `src` (its alt text shows).
- **The host fills them** (Core `HtmlExportImages.EmbedAsync`), deciding again, never trusting the page's list:
  - folder images only through `DocumentFolderFiles.Resolve` (containment, image types, 64 MB cap, no reparse points);
  - remote images only when the policy the page renders with allows remote content, only through the host fetcher
    (`RemoteContentProxies.Images`: public addresses only), and only a 200 answer with an `image/*` type;
  - a token must have the exact shape, be listed once and appear exactly once in the file as `src="<token>"`;
  - the same URL is read once; the embedded total is capped at 256 MB.
  Any image not embedded gets `src=""` and is reported; every token left in an `src` is removed, so the file never refers
  to one. The policy is read after the page answered, so blocking remote content during an export is honoured.
- **Blocked remote images** (remote content not allowed for the document) stay exactly as the preview shows them: the
  dashed box with the alt text and the title "Remote image not loaded: <url>". The URL is only in that title; nothing in
  the file loads it (and the file's CSP would block it, ADR 0602). They are the document's policy, not an omission, so
  they are not reported.

## Consequences

- No image bytes on the bridge; the host decides what a shared file contains, with the same code paths as the preview.
- An image that the preview shows but whose file changed or vanished since is embedded as it is now, or reported.

## Not verified

- The remote path is tested with a fake fetcher (Core) and by reasoning about `RemoteResourceProxy`, which has its own
  tests; no export test fetched a real remote image.

## Amendment (2026-12-21, folio-927.11): every use of a picture counts

The 256 MiB limit counted a picture once although its data is in the file at every place that shows it. Now each use counts; uses that
no longer fit are left out like other images past the limit (alt text, named in the export's message). The file is still read once.
Writing the data once and referring to it (CSS, SVG `use`) was not chosen: `img` with its alt text, size and `srcset` behaviour would be
lost. The export of an HTML document (ADR 0630) already counted each use.
