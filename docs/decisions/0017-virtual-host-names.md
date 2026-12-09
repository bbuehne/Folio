# 0017. Virtual host names under .invalid, with minimal access kinds

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 2 serves the web layer to WebView2 from local files via
`SetVirtualHostNameToFolderMapping`. Rendered Markdown needs relative images
from the document's folder. User HTML runs in a separate environment (SPEC 5.6)
and must never be same-site with app pages. Microsoft's docs (checked
2026-12-09):

- Choose names real sites never use; RFC 6761 reserves `.example`, `.test`,
  `.invalid`. `.local` works but can delay navigations.
- Use distinct host names for folders from sources with different trust.
- Access kinds: `Deny` blocks all cross-origin access; `DenyCors` allows DOM
  loads (`img`/`script`/`iframe` src) but denies fetch/XHR; `Allow` allows both.
- Mapping changes may need a page reload; mappings cover dedicated/shared
  workers but not service workers; host names are canonicalized, and a trailing
  dot is **not** normalized (`example.com.` differs from `example.com`).

## Decision

| Host | Maps to | Access kind | Environment |
|---|---|---|---|
| `app.folio.invalid` | `<exe dir>\web` | `Deny` | app |
| `doc-<16 hex of SHA-256(normalized folder path)>.folio.invalid` | the document's folder | `DenyCors` | app |
| `<same hash>.folio-user.invalid` | the document's folder | `Deny` | user content |

- Page script cannot read files from the document host (no CORS); relative
  data files go through the bridge (ADR 0022).
- The per-tab page adds its document mapping before navigating; Save As to
  another folder adds the new mapping and reloads the page.

## Consequences

- User pages live on a different registrable domain (`folio-user.invalid`),
  so they are never same-site with app pages.
- Origin checks compare exact strings; the trailing-dot rule means the
  validator must reject `app.folio.invalid.` explicitly (ADR 0023 tests).
- Not verified: how `.invalid` names interact with WebView2 cookie or
  storage partitioning; Folio does not rely on either.

## Alternatives considered

- **`.example` or `.test`:** equally valid per RFC 6761; `.invalid` states
  most clearly that the name can never resolve.
- **One host for app and documents:** mixes trust levels, against Microsoft's advice.
- **`file://` URLs:** no origin isolation and inconsistent loading rules.

## References

- SPEC 2, 3.4, 4.1 (relative images), 5.6
- ARCHITECTURE 5.1, 5.2, section 11 item 4; ADR 0020, 0022
- Beads: folio-7aq.2, folio-7kw.6
- SetVirtualHostNameToFolderMapping: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.setvirtualhostnametofoldermapping
- CoreWebView2HostResourceAccessKind: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2hostresourceaccesskind
- RFC 6761: https://www.rfc-editor.org/rfc/rfc6761
