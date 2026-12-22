# 0404. Remote content in the HTML view: off by default, allowed per document or by a setting; the request filter decides, CSP is a second gate

- **Status:** Accepted (revisit); amended 2026-12-10 by [ADR 0407](0407-remote-content-public-addresses-through-a-host-proxy.md): allowed remote requests are fetched by the host and reach public addresses only (closes the DNS gap below)
- **Date:** 2026-12-10
- **Task:** folio-7kw.6

## Context

SPEC 5.6 does not say whether user HTML may load remote resources. Markdown blocks them by default with a bar to allow
them (ADR 0234). A rendered page fetching from the network reveals that the document was opened, and from where.

## Decision

- **Off by default.** A remote request is answered 403 by the request filter and counted. When at least one was refused,
  a bar shows "Remote content is blocked (N requests)" with **Load remote content for this document**
  (`DocumentTabViewModel.RemoteContentAllowed`, this session only).
- New setting **`html.allowRemoteContent`** (default false; Settings window, HTML section). It is separate from
  `markdown.allowRemoteContent`.
- Even when remote content is allowed, the filter never passes `localhost`, `*.localhost`, `*.invalid` (Folio's hosts),
  single-label names, loopback/private/link-local IP literals, user names in URLs, or schemes other than http/https.
- **CSP** on every response (`UserContentPolicy.ContentSecurityPolicy`): fetch directives allow `'self' data: blob: https: http:`,
  so a remote request **reaches the filter** (which refuses it and counts it, or passes it on). `object-src 'none'`,
  `form-action 'none'`, `base-uri 'self'`, `manifest-src 'none'`. A `sandbox` with `allow-same-origin allow-forms allow-popups`,
  plus `allow-scripts` only while scripts are on, and no modals, downloads, top navigation or escaping popups.

## Consequences

- A first version also left `https:` out of the CSP while remote content was off. Chromium then dropped the requests
  before the filter saw them, so the bar never appeared. Found by the real-WebView2 test and fixed in commit e226d5d.
- **Corrected 2026-12-21 (ADR 0857):** blocking remote content covers the requests of the page, not its links, so it is not a complete
  boundary around the page by itself. Links ask the user first (ADR 0857).
- **Known gap:** the filter cannot resolve names, so a public DNS name that resolves to a private address is passed on
  once remote content is allowed. Same limit as the Markdown preview. Remote content stays off unless the user allows it.
- The sandbox's missing `allow-downloads` stops downloads before `DownloadStarting` fires. The handler stays as a second gate.

## Alternatives considered

- **Share the Markdown setting:** HTML pages run scripts and can do far more with a network than Markdown images.
- **Allow remote by default:** every opened page would reach the network with no visible sign.

## References

- SPEC 5.6; ADR 0234; ARCHITECTURE 5.3.
- https://developer.mozilla.org/docs/Web/HTTP/Headers/Content-Security-Policy/sandbox

## Amendment 2026-12-10 (ADR 0407; folio-7kw.11)

- The known gap is closed. An allowed remote request is no longer passed to Chromium's network stack: the filter answers it
  with what the host fetched (`RemoteContentProxies.Pages`), which resolves the name itself (5 s timeout; a failure blocks),
  keeps only public addresses that are not this machine's, and connects to exactly those, so a public name resolving to a
  private address, or rebinding to one between checks, is refused (403, activity `RemoteRefused`). Methods GET, HEAD, POST,
  PUT, PATCH, DELETE, OPTIONS; request bodies up to 8 MiB; answers up to 64 MiB, buffered; 30 s; no cookies or
  `Authorization` sent, no `Set-Cookie` kept; redirects are passed back to the view, which asks again through the filter.
- `IsRemoteWebUri` uses the shared rule (`RemoteAddressPolicy.CheckUrl`) plus its own `.invalid` rule: also `0x7f.1`,
  `2130706433`, `[::ffff:127.0.0.1]`, `127.0.0.1.`, `.local`, `home.arpa` and `.internal` are refused before any fetch.
- Every proxied answer carries an extra `Content-Security-Policy: connect-src https: http: data: blob:`, so a remote frame or
  worker cannot open a WebSocket (which never reaches the filter). Remote service worker scripts are refused.
- Still not covered (folio-qd3): WebTransport, WebRTC and `<link rel=preconnect>`, which never raise `WebResourceRequested`.
