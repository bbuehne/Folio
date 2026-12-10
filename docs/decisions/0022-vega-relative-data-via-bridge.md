# 0022. Vega relative data files are read through the bridge, not CORS

- **Status:** Accepted (revisit); built by [ADR 0310](0310-chart-data-files-through-a-bridge-request.md) (folio-7aq.20) as `content.readData {docId, url} -> {text}` instead of `fs.readRelative`: text only (no base64), and also remote data when the document allows remote content
- **Date:** 2026-12-09

## Context

SPEC 4.1: Vega/Vega-Lite data "may be inline or a relative file path next to
the document". Vega loads URL data with fetch/XHR. The document-folder virtual
host uses `DenyCors` (ADR 0017), which allows `img`/`script` loads but denies
fetch/XHR. Switching it to `Allow` would let any script in the preview read any
file in the document folder and below.

## Decision

- Keep `DenyCors` on the document host.
- Relative data paths in Vega specs are resolved through the bridge request
  `fs.readRelative {docId, path, as}` (M2). Core enforces: path resolves to the
  document's folder or below (after normalization, no `..` escape, no symlink
  or junction escape), size cap, text or base64 only.
- The renderer gives vega-embed a custom loader that calls the bridge for
  relative URLs and refuses everything else unless remote content is allowed.

## Consequences

- One audited code path for file reads from the page, with Core unit tests for
  traversal and size limits.
- The same mechanism serves other relative-file needs (GeoJSON files if added).
- Not verified: the exact vega-embed/vega loader API for a custom loader in the
  pinned version; folio-7aq.8 checks it via Context7 before implementing.

## Alternatives considered

- **`Allow` on the document host:** simplest, but turns the preview into a
  general file reader for the folder.
- **Inline data only:** contradicts SPEC 4.1.

## References

- SPEC 4.1, 3.4
- ARCHITECTURE 5.2, 6.6 (`fs.readRelative`), section 11 item 9; ADR 0017, 0023
- Beads: folio-7aq.8 (Vega), folio-7aq.5 (links and remote content), folio-7aq.1 (bridge)
- CoreWebView2HostResourceAccessKind: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2hostresourceaccesskind
- vega-embed: https://github.com/vega/vega-embed
