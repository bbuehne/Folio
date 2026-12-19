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
- **Limits (folio-qs3; see the addendum below: buffering stays, a manual system proxy is now used):** answers are buffered: above 20 MiB (Markdown) or 64 MiB (HTML) a single answer fails; `Range`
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

## Addendum 2026-12-19 (folio-qs3): answers stay buffered; a manual system proxy is used as a CONNECT tunnel to the checked address

- **Status:** Accepted (revisit). Also amends ADR 0310 (chart data: "no proxy") and closes the question of `folio-xqi`.

**1. Streaming is not allowed by WebView2, so answers stay buffered.** The .NET reference for
`CoreWebView2WebResourceResponse.Content` (and the Win32 `ICoreWebView2WebResourceResponse::get_Content`, checked 2026-12-19,
SDK 1.0.4370.26 to 1.0.4438-prerelease) says: "Stream must have all the content data available by the time the
WebResourceRequested event deferral of this response is completed." A stream that is still being filled from the network when
the deferral completes is outside that contract (it may happen to work in one runtime and stall or truncate in another), and
there is no other response API for incremental content. So nothing changes: 20 MiB (Markdown images) and 64 MiB (HTML view)
per answer, 6 at a time per proxy, `Range` forwarded so media still loads in parts; a single answer above the cap fails (502,
reason "the answer is larger than N MiB"). Not done, and why: spooling large answers to a temporary file would also meet the
contract and lower memory, but it writes remote bytes to disk and does not let anything above the cap through; it is not needed
while the caps hold. The real streaming option stays the in-process forward proxy listed under Alternatives (Chromium connects
to it with `--proxy-server` and it checks each CONNECT); not pursued here.

**2. Proxy.** The handler's own proxy support cannot be used: with `UseProxy` the handler sends the *name* to the proxy
(`CONNECT name:443`, or an absolute-form request for http), and the proxy resolves it itself, which is exactly the second,
unchecked resolution ADR 0407 removed. Instead the handler keeps `UseProxy = false` and the guard's `ConnectCallback` does the
tunnelling:

- `RemoteAddressGuard.ConnectAsync` first resolves and checks the name exactly as before (`ResolveAllowedAsync`: public, not this
  machine's, 5 s). Only then, if a manual proxy applies to the URL's scheme and host, `RemoteProxyTunnel` connects to the proxy
  and sends `CONNECT <checked IP literal>:<port> HTTP/1.1` (IPv6 in brackets), for each allowed address in turn until the proxy
  answers 2xx; the stream after the proxy's answer head is returned. The handler then speaks to that stream as to a direct
  connection: TLS with the URL's host as SNI and for certificate validation, and `Host: <name>` in an origin-form request.
- The proxy is never given a name for the target, so it has nothing to resolve and cannot be steered to another (internal)
  address; a refused name never reaches the proxy at all (the check runs first). Each new connection resolves and checks again,
  so rebinding between connections is refused as before. The proxy itself is the user's own configured server and may be on a
  private or loopback address; it is not judged by the public-address rule (it is not the document's target).
- Settings: `WindowsSystemProxy.Current` reads `WinHttpGetIEProxyConfigForCurrentUser` (the active connection's Internet
  settings, cached 10 s): the "Use a proxy server" list (`host:port` for all, or `http=...;https=...`; `socks=` and `https://`
  proxies are not used, user info in the proxy URL is refused) and the bypass list (`<local>`, `*` patterns, optional port;
  a bypassed host connects directly, still only to the checked address). `RemoteAddressGuard.ForSystem()` is used by the Markdown
  image and HTML view proxies and by chart data; a guard created without settings connects directly (tests, export helpers).
- **Not supported, with a clear message:** automatic configuration (WPAD auto-detect or a PAC script). Evaluating a PAC
  script means running a JavaScript file from the network in the host; WinHTTP can do it, but its answer is only "which proxy",
  and adding it is a separate decision. With only automatic configuration, Folio connects directly; a failed or timed-out
  request's reason then ends with "Windows is set to find its proxy automatically (PAC script or auto-detect); Folio does not use
  an automatic proxy configuration for remote content. Set a proxy server manually ...". When both are set, the manual server is
  used. Proxy authentication is not supported (no credentials are sent): a `407` fails with "the proxy server ... requires
  sign-in; Folio does not send proxy credentials". An unreachable proxy fails with "the proxy server ... could not be reached".
  Some proxies allow CONNECT only to port 443; plain-http remote content through such a proxy fails with the proxy's status in
  the reason (an absolute-form http request would let the proxy resolve the name, so it is not used as a fallback).
- Environment variables (`HTTPS_PROXY` and friends) are not read: Folio follows the Windows setting only.

**Tests (Core, loopback only, no internet):** `SystemProxyTests`: through a fake CONNECT proxy the CONNECT target is the
checked `127.0.0.1:port` and the server sees `Host: pinned.example:port` in origin form; a name resolving to `::1`/`10.0.0.7`,
a private literal and `localhost` are refused and the proxy gets no connection; a rebound second answer is refused and the proxy
saw only the first, checked literal; https through the proxy sends SNI `pinned.example` (recorded by a TLS server's certificate
selection callback); a 407 and an unreachable proxy fail with their reasons; a bypassed host goes direct; with only a PAC URL a
failed direct connection carries the note; the proxy string, bypass list and CONNECT request formats. The fake proxy opens a
tunnel only to an IP literal, so a name sent to it would fail the tests.

**Not verified:** a real corporate proxy (Squid, Zscaler, Windows-integrated auth) and the WebView2 path end to end through a
proxy (the App.Wpf `RemoteContentProxyTests` run without a proxy configured); `WinHttpGetIEProxyConfigForCurrentUser` was
called on this machine (no proxy set) and returned without error, but its parsing of a real configured value is covered only
by the string tests.

### Platforms

- **Logic:** Core (`RemoteAddressGuard`, `RemoteProxyTunnel`, `SystemProxySettings`); the shell only passes `ForSystem()`.
- **Platform services:** the system proxy setting, behind `Func<SystemProxySettings>`; Windows: `WinHttpGetIEProxyConfigForCurrentUser`.
- **macOS:** WKWebView has no request filter like `WebResourceRequested` for http(s); a `WKURLSchemeHandler` serves only custom
  schemes, so remote content would be rewritten to a Folio scheme and fetched by the same Core proxy. Its `urlSchemeTask`
  takes `didReceive(_ response)` then any number of `didReceive(_ data)` calls before `didFinish()`, so macOS can stream answers
  (the cap becomes a byte budget on the stream, cut off with `didFailWithError`; not checked against current Apple pages, which
  did not render for the fetcher: verify when the port starts). Proxy settings come from
  `CFNetworkCopySystemProxySettings` (manual HTTPS proxy and exceptions list; PAC likewise unsupported).
- **iOS companion (iPhone, iPad):** same as macOS (WKURLSchemeHandler streaming; system proxy from the same CFNetwork call, which
  also reflects MDM-pushed proxies). The companion shows remote content only if it renders previews itself.
- **Data and protocol:** nothing stored or sent; settings are read live.
- **Web layer:** unchanged.
- **Linux (later):** no single system proxy setting; GNOME/KDE settings or `https_proxy` would be the source, behind the same function.

**References:** https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2webresourceresponse.content ;
https://learn.microsoft.com/microsoft-edge/webview2/reference/win32/icorewebview2webresourceresponse ;
https://learn.microsoft.com/dotnet/api/system.net.http.socketshttphandler.connectcallback ;
https://learn.microsoft.com/windows/win32/api/winhttp/nf-winhttp-winhttpgetieproxyconfigforcurrentuser ;
https://learn.microsoft.com/windows/win32/api/winhttp/ns-winhttp-winhttp_current_user_ie_proxy_config ;
https://developer.apple.com/documentation/webkit/wkurlschemetask ; RFC 9110 section 9.3.6 (CONNECT).
