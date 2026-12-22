# 0233. Document-folder images are served by the request filter, not a virtual host mapping

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.5

## Context

Relative images in a Markdown document (`![x](images/a.png)`) must load from the document's folder,
read-only, per tab, and never from outside it. ARCHITECTURE 5.2 planned a virtual host mapping per
document, `doc-<hash>.folio.invalid` -> folder with access `DenyCors`, set before navigation, with a page
reload on Save As to another folder.

The WebView2 documentation says a changed mapping "might not be applied to the current page and a
reload of the page is needed". Measured in the real WebView2 during this task (in-process App.Wpf test,
later removed): a mapping set *before* navigation served images, also after a reload; a mapping added
to an already loaded page did not serve them (the image errored). Folio's pages are often loaded before
the document is known: the pre-warmed spare page (ADR 0130) is adopted by whatever document opens next,
Save As changes the folder of a live page, and a recreated WebView must get the folder again. Each would
need a page reload, which costs the Monaco view state and a re-handshake.

## Decision

- No mapping for document folders. The page uses `https://doc-<16 hex>.folio.invalid/` as before
  (`DocumentFolderHost`: first 8 bytes of the SHA-256 of the upper-cased normalized folder path), and
  the host's `WebResourceRequested` filter (which WebView2 does raise for a host that has no mapping)
  answers requests to it itself (`RequestBlocker.ServeDocumentFile`):
  - only for the tab's current policy host, only `GET` in the `Image` resource context; any other
    request to the host gets 403;
  - `Folio.Core.Preview.DocumentFolderFiles.Resolve` decides the file: https on the default port, the
    exact host, no user name; no encoded `/`, `\` or NUL, no raw `\`; every decoded segment a plain name
    (not empty, `.` or `..`, no trailing dot or space, no `:` so no drive or alternate data stream, no
    reserved device name such as `CON` or `COM1`, no invalid file-name character); the full path must be
    inside the folder; no file or folder on the way may be a reparse point (symbolic link, junction);
    image extensions only (png, jpg, jpeg, gif, webp, avif, bmp, ico, svg); at most 64 MiB;
  - a refused or missing file gets 404; a served one gets `Content-Type` from the extension,
    `Cache-Control: no-store` (the preview is a live view of files agents rewrite) and
    `X-Content-Type-Options: nosniff`, from a stream opened with `FileShare.ReadWrite | Delete` so an
    agent rewriting the image is never blocked.
- The policy (`PreviewContentPolicy {Folder, HostName, RemoteAllowed}`) is set on the view
  (`IContentPolicyTarget.ApplyContentPolicyAsync`) and read per request, so it applies to the very next
  request of a loaded page and survives a recreated WebView. `BridgeSession` applies it to the host
  before the page learns it (`doc.open.contentPolicy`, `content.policy`), on open, Save As (file path
  change), the per-tab "Load" and a settings change.
- An untitled document has no folder: no host, every relative image blocked in the page.
- The page's URL policy refuses relative paths that climb out (`../`, encoded or not), root-absolute
  paths and encoded separators before any request; the host refuses them again.

## Consequences

- Equivalent to `DenyCors` for Folio's purposes: the page can show the images but cannot read them
  (CSP `connect-src 'self'` stops `fetch`, and the filter answers only image requests).
- Each image request crosses to the host thread and does a few file-system checks; fine for documents
  with tens of images. Large media is not served (no audio or video in the preview).
- Tests: Core `DocumentFolderFilesTests` (traversal, encoded tricks, device names, ADS, junction,
  other hosts), App.Wpf `ContentPolicyTests` with real WebView2 (images load once the policy names the
  folder even in a loaded page; 19 traversal and absolute-path attempts fail; a new folder replaces the
  old), Playwright `content.spec.ts`, FlaUI `PreviewTests` (a relative image loads in the real app).
- ARCHITECTURE 5.1/5.2 updated. Revisit if WebView2 starts applying mapping changes to live pages.

## Amendment 2026-12-10 (folio-53e)

"An agent rewriting the image is never blocked" is not true: the response is an open `FileStream` that WebView2 reads and
disposes later, and while it is open another program's rename over the image fails on Windows (ADR 0375). The fix (read
the bytes and close, serve a `MemoryStream`) is folio-64r.

## Amendment 2026-12-12 (folio-64r)

Fixed by ADR 0813: the image is read whole into memory with `FileShare.ReadWrite | Delete` (`DocumentFolderFiles.Load`,
same rules and 64 MiB cap), closed, and served from a `MemoryStream`, off the WebView2 thread with a deferral. Headers,
types and the 404 answer are unchanged. The Explorer preview handler does the same.

## Addendum 2026-12-21 (folio-yzu.5)

A file is served only under the name it has on disk. After the containment checks, each segment of the request is compared with the
name in its folder (`NameOnDisk`); only the case may differ, and a name that cannot be read is refused. So the name rules always
look at the real name, not at a short (8.3) name of it. Volumes without short names behave the same. The device names with
superscript digits (`COM¹`) are refused too. The rule is in the shared `DocumentFolderFiles.ResolveEncodedPath`, so it holds for Markdown
images, chart and map data (ADR 0310), the HTML view (ADR 0401), rich copy and HTML export.

**Platforms:** Core only. Windows asks `FindFirstFileW`; other systems list the folder.
