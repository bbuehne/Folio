# 0401. An HTML document is served from a per-folder host; only its folder and subfolders are reachable

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7kw.6

## Context

SPEC 5.6 limits local access to the document's folder. A `file:` URL would give the page every file the user can read,
and a virtual host mapping (`SetVirtualHostNameToFolderMapping`) follows links and serves dotfiles with no hook to refuse them.

## Decision

- The document loads from `https://<16 hex>.folio-user.invalid/<name>`. The label is the first 8 bytes of SHA-256 of the
  normalized, upper-cased folder path (`UserContentHost`). Each folder is its own origin, so storage is never shared
  between folders, and the host never matches the app (`app.folio.invalid`) or the Markdown preview's image hosts.
- The **request filter is authoritative** (`WebResourceRequested` for all URLs and contexts). A request to the document's
  own host is answered from `UserContentFiles.Resolve`: only `GET`/`HEAD`; no segment starting with `.` or `%2e` (dotfiles,
  `.git`, encoded traversal); the shared resolver (`DocumentFolderFiles`) refuses separators, drive and UNC paths, and any
  symbolic link or junction on the way. Files are at most 64 MiB, read whole and closed (ADR 0375). Any other host is refused.
- The document URL itself serves Core's buffer, not the file (ADR 0402).
- Service-worker script requests are refused, so no worker can outlive the page and answer the folder's requests itself.

## Consequences

- Tested in Core (`UserContentTests`: traversal, encoded separators, dotfiles, a real junction made with `mklink /J`, a file
  symlink when the machine allows it) and with a real WebView2 (`HtmlPreviewTests`: fetch, XHR, img, script, CSS and frames
  to parent files, other folders' hosts, the app host, `file:` URLs and junctions all fail; same-folder files load).
- Chromium collapses `%2e%2e` before the filter sees it, so such requests arrive as an in-folder path that does not exist.
- A page can read every non-dot file in its folder tree. That is the scope SPEC 5.6 grants.

## Alternatives considered

- **`SetVirtualHostNameToFolderMapping`:** no per-request refusal (dotfiles, links), and the request filter could not
  serve the unsaved buffer.
- **`file:` URLs:** no origin per folder, and the whole disk is reachable.

## References

- SPEC 5.6; ADR 0233 (document-folder host of the Markdown preview), ADR 0375.
- https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2.addwebresourcerequestedfilter

## Addendum 2026-12-21 (folio-yzu.5)

The rule about names that start with a dot now applies to the name on disk: the shared resolver serves a segment only when it is
that name (ADR 0233, addendum 2026-12-21).
