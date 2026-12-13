# 0407. Remote preview content reaches only public addresses: the host resolves, checks and connects, Chromium never does

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-nbp (also folio-7kw.11, folio-s47)
- **Amends:** [ADR 0234](0234-remote-content-bar-setting-and-network-enforcement.md) (remote images), [ADR 0404](0404-html-view-remote-content-and-csp.md) (HTML view), [ADR 0310](0310-chart-data-files-through-a-bridge-request.md) (chart data now uses the shared rule)

## Context

Once the user allows remote content (the per-document "Load" or `markdown.allowRemoteContent` / `html.allowRemoteContent`),
the request filters let a remote request through to Chromium's network stack. Two gaps followed:

1. The Markdown preview filter (ADR 0234) checked nothing about the address: `http://127.0.0.1/`, `http://192.168.1.1/`
   and `http://localhost/` passed (folio-nbp). Chart data already refused them (ADR 0310), so the two disagreed (folio-s47).
2. The HTML view filter (ADR 0404) refused only literal private addresses and a few local names. A public DNS name that
   resolves to `127.0.0.1` or `10.x` passed (folio-7kw.11). The HTML view runs the document's scripts, so a page could use
   `fetch` against a local service and, with the right CORS answer, read it.

The filter (`WebResourceRequested`) sees a URL, not an address. Two ways to make the address count:

- **Check, then let Chromium go:** resolve the name in the filter, and if every address is public let the request continue.
  Chromium then resolves the name again for its own connection. An attacker's DNS server can answer the first query with a
  public address and the second with `127.0.0.1` (TTL 0): classic DNS rebinding. Windows' DNS cache does not hold TTL-0
  answers, and Chromium has its own resolver and cache, so nothing ties the two answers together. The gap is real and is not
  bounded by anything Folio controls.
- **Fetch in the host:** the filter does not let the request continue at all. The host fetches it with an `HttpClient` whose
  connect callback resolves the name, keeps only allowed addresses and connects a socket to exactly one of those, then answers
  the web view with the result (`CoreWebView2WebResourceResponse`). Chromium never resolves or connects. There is no second
  resolution, so there is nothing to rebind.

## Decision

**Fetch in the host.** One policy in `Folio.Core.Net`, used by the Markdown preview, the HTML view and chart data:

- **`RemoteAddressPolicy`** (pure, no network):
  - `IsPublicAddress`: IPv4 refuses 0/8, 10/8, 100.64/10 (CGNAT), 127/8, 169.254/16, 172.16/12, 192.0.0/24, 192.0.2/24,
    192.88.99/24, 192.168/16, 198.18/15, 198.51.100/24, 203.0.113/24, 224/4 and 240/4. IPv6 passes only global unicast
    `2000::/3`, and there not 2001::/23 (Teredo, benchmarking, ORCHID), `2001:db8::/32` or `3fff::/20` (documentation).
    IPv4-mapped (`::ffff:a.b.c.d`), well-known NAT64 (`64:ff9b::/96`) and 6to4 (`2002::/16`) addresses are judged by the IPv4
    address they carry; IPv4-compatible (`::a.b.c.d`), local-use NAT64 (`64:ff9b:1::/48`), loopback, unspecified,
    link-local, site-local, unique-local (`fc00::/7`) and multicast never pass.
  - `CheckUrl` / `CheckHost` / `CheckHostName`: http or https, no user name; the host in its resolvable form (`Uri.IdnHost`:
    punycode, compatibility characters folded, so `ＬＯＣＡＬＨＯＳＴ` is `localhost`), lower case, trailing dots removed.
    A host that `IPAddress.TryParse` reads is a literal in any spelling (`127.1`, `0x7f.1`, `2130706433`, `0177.0.0.1`,
    `127.0.0.1.`, full-width digits) and must be public. A name must not be `localhost`/`*.localhost`, `*.local` (mDNS),
    `home.arpa`, `*.internal`, a Folio host (`*.folio.invalid`, `*.folio-user.invalid`) or a single label
    (`http://router/` resolves through suffix search, LLMNR or NetBIOS). This is an early refusal only.
- **`RemoteAddressGuard`**: the decision that counts. `ResolveAllowedAsync(host)` re-runs the checks, resolves the name with
  `Dns.GetHostAddressesAsync`, **bounded by a 5 s timeout** (a cancellation token and `WaitAsync`, so a resolver that ignores
  cancellation still cannot hold the request), and keeps the addresses that are public and **not one of this machine's own
  addresses** (`MachineAddresses`: every interface's unicast addresses, re-read at most every 10 s). A name that does not
  resolve, resolves too slowly or resolves only to refused addresses is refused. `ConnectAsync` is the `ConnectCallback` of
  every handler it creates: it connects a socket to exactly the addresses it kept. Handlers use no proxy (a proxy would
  connect for us), no cookies and no credentials; redirects, when followed, are new connections through the same callback.
- **`RemoteResourceProxy`**: fetches a web view's request (method, URL, headers, body) and returns status, headers and body.
  It never throws for network, HTTP or size problems: a refusal is 403, a failure 502, a timeout 504, a too-large request
  body 413. Request headers lose `Cookie`, `Authorization`, `Referer`, `Proxy-*`, hop-by-hop, `Accept-Encoding` (the handler
  decompresses) and conditional headers (`If-None-Match` and friends, so the view never gets a 304 for a cache entry it does
  not have); `Range` and `If-Range` pass, so media can still load in parts. Answers lose `Set-Cookie`, hop-by-hop,
  `Content-Length`, `Content-Encoding`, `Alt-Svc` and `WWW-Authenticate`. The body is **buffered whole** (WebView2 requires
  the content complete when the deferral completes) up to a cap, at most 6 requests at a time per proxy.
  - `RemoteProxyOptions.Images` (Markdown preview): GET only, redirects followed by the host (at most 3, each hop checked;
    the image's URL does not matter to the page), 20 MiB, 20 s.
  - `RemoteProxyOptions.Pages` (HTML view): GET, HEAD, POST, PUT, PATCH, DELETE, OPTIONS; request bodies up to 8 MiB; a
    redirect is **passed back** to the view, which asks again through its filter (so a document's URL stays the URL it was
    served from); 64 MiB; 30 s; and an extra `Content-Security-Policy: connect-src https: http: data: blob:` on every answer.
    WebSockets never reach `WebResourceRequested`, so a remote frame or worker could otherwise open one to a rebound name;
    with that header its `connect-src` has no `ws:`, `wss:` or `'self'` (`'self'` would allow `wss:` to its own host). The
    document's own CSP (ADR 0404) already lists only `'self' data: blob: https: http:`, which does not match `ws:`/`wss:` on
    other hosts.

**Wiring (WPF, kept small).** `RemoteContentProxies` holds one `Images` and one `Pages` proxy per process. `RequestBlocker`
(Markdown) and `HtmlPreviewView` (HTML) take a deferral for an allowed remote request, run the fetch on the thread pool,
and set the response back on their WebView2 thread. Every path sets a response (403 if anything fails), because a deferral
completed without one lets WebView2 fetch the request itself. `AppPagePolicy.IsRemoteImageUri` and
`UserContentPolicy.IsRemoteWebUri` use `RemoteAddressPolicy.CheckUrl`, so private literals and local names are still refused
by the filter before any fetch (activity `RequestBlocked`). New activities: `WebHostActivityKind.RemoteImageRefused` and
`HtmlViewActivityKind.RemoteRefused` (the fetcher refused or failed; `Detail` says why). `RemoteImageAllowed` and
`RemoteAllowed` now mean "passed the filter and handed to the host's fetcher". The HTML view also refuses remote service
worker scripts, as it does for the folder (ADR 0401). `RemoteDataFetcher` (chart data) keeps its behaviour and now uses the
same guard, so it also refuses this machine's own addresses and the extended IPv6 ranges.

## How the time-of-check/time-of-use gap is closed

The host checks the addresses and connects to those same `IPAddress` values in the same call; no other component resolves
the name for that connection. A rebinding DNS server can change its answer between two connections, but each connection
is checked on its own, so a later private answer is refused (`RemoteResourceProxyTests.The_connection_goes_to_the_checked_address_and_a_rebound_answer_is_refused`).
Pooled keep-alive connections stay on the address checked when they were opened.

## Consequences

- Remote content can no longer reach loopback, private, link-local, CGNAT, unique-local or this machine's addresses through
  the request filter, whether written as a literal or reached through a name. Remote content still stays off until the user
  allows it.
- Remote requests no longer share Chromium's HTTP cache, cookies or connection pool: every load is a fresh host fetch, and no
  cookie is sent or kept. Remote sites that need cookies or `Authorization` do not work in the HTML view. TLS is .NET's
  (system trust store); certificate errors fail the request (the view could not have overridden them anyway).
- **Residual risk (folio-qd3), closed by [ADR 0820](0820-html-view-chromium-connects-nowhere.md):** paths that never raise `WebResourceRequested` are not covered: WebTransport (QUIC; allowed
  by `connect-src https:`), WebRTC ICE/STUN packets to any host and port, and `<link rel=preconnect>` (a TCP/TLS connect
  with no request). None can carry an HTTP request to a local web service, but they can reach local ports. DNS prefetch
  still leaks names to the resolver.
- **Limits (folio-qs3):** answers are buffered: above 20 MiB (Markdown) or 64 MiB (HTML) a single answer fails; `Range`
  keeps video working in parts. Networks that require an HTTP proxy cannot load remote content in Folio (no proxy, as for
  chart data). Up to 6 answers at a time per proxy, so memory is bounded by 6 times the cap.
- Tests: Core `RemoteAddressPolicyTests` (the address table, every literal spelling and local name refused without the
  network, the guard: private answers refused, mixed answers filtered, own addresses, refused names never resolved, a
  failing, empty or hanging resolver blocks within the timeout, caller cancellation propagates), `RemoteResourceProxyTests`
  (loopback literals and a name resolving to loopback refused before a byte is sent; rebinding between connections refused;
  header and body rules; page redirects passed back, image redirects followed with each hop checked; size, timeout, HEAD),
  `RemoteDataFetcherTests` and `UserContentTests` (new rows for odd spellings and local names); App.Wpf
  `AppPagePolicyTests` (new rows) and a real-WebView2 `RemoteContentProxyTests` (an image on a name only the host can
  resolve loads; a name resolving to a refused address is refused and the server on it gets no request; a loopback literal
  is blocked by the filter).

## Alternatives considered

- **Check in the filter, then let Chromium connect:** leaves the rebinding gap described above.
- **A local forward proxy for the whole environment** (`--proxy-server` pointing at an in-process proxy that checks each
  CONNECT): covers every HTTP and WebSocket path and streams, but means a listening socket other local programs can use,
  an HTTP/1.1 forward proxy to write and maintain, and a change to how the WebView2 environments are created (shared
  browser arguments). Kept as the option if folio-qs3 needs streaming.
- **Chromium's Private Network Access:** enforcement for subresources is still partial and is not under Folio's control
  across runtime versions.

## References

- ADR 0234, 0310, 0401, 0404; ARCHITECTURE 5.3, 5.5; SPEC 4 (remote images), 5.6.
- RFC 6890 (special-purpose address registries), RFC 6761 (`.invalid`, `.localhost`), RFC 8375 (`home.arpa`), RFC 9637
  (`3fff::/20`), RFC 6052 (NAT64), RFC 3056 (6to4), RFC 4291 (IPv4-mapped and -compatible).
- WebView2: `CoreWebView2WebResourceResponse.Content` must be complete when the deferral completes; `WebResourceRequested`
  is raised for http, https and file URLs (not WebSockets).
