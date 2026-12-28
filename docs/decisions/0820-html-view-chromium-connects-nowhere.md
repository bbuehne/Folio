# 0820. HTML view: Chromium itself connects nowhere (browser arguments on the user-content environment)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-qd3 (discovered from folio-nbp)
- **Amends:** [ADR 0400](0400-html-view-own-environment-thread-and-lockdown.md) (environment creation),
  [ADR 0407](0407-remote-content-public-addresses-through-a-host-proxy.md) (its "Residual risk" paragraph)

## Context

ADR 0407 answers every request that raises `WebResourceRequested` from the host: the folder, or the host's fetcher, which
connects only to a public address it checked. A user's HTML document runs scripts by default, and some Chromium network paths
never raise that event. Measured against a real runtime (WebView2 158.0.4370.61, SDK 1.0.4370.26) with one listener per path
on 127.0.0.1, before this change (`HtmlNetworkPathTests`, remote content blocked and allowed gave the same result):

| Path | Reached its 127.0.0.1 listener before | Raises `WebResourceRequested`? |
| --- | --- | --- |
| WebRTC STUN (`stun:127.0.0.1:<udp>`) | yes, STUN binding requests (UDP) | no |
| WebRTC TURN over UDP | yes (UDP) | no |
| WebRTC TURN over TCP (`?transport=tcp`) | yes, a TCP connection carrying a STUN/TURN message | no |
| WebTransport (`https://127.0.0.1:<udp>/`) | yes, QUIC Initial packets (1250 bytes); `connect-src https:` allows it | no |
| `<link rel=preconnect>` to an address (http and https) | yes, TCP connections (a TLS ClientHello for https) | no |
| `<link rel=preconnect>` to a name (`localhost`) | yes, a TCP connection | no |
| Speculation-rules prefetch (`<script type=speculationrules>`) | yes, a full `GET /prefetch HTTP/1.1` | no |
| WebSocket (`ws://127.0.0.1`) | no: the CSP has no `ws:`/`wss:` source (ADR 0404, 0407) | no |
| `navigator.sendBeacon`, `fetch(..., {keepalive: true})` | no | **yes**: the filter refused them (activity `RequestBlocked`) |
| `<link rel=dns-prefetch>` | not observable by the test (a DNS query, no connection) | no |

The speculation-rules prefetch matters most: it is a real HTTP request to a local service, made by Chromium on the page's
behalf. WebRTC and preconnect reach any local port; WebTransport sends QUIC handshakes.

## Decision

The user-content environment is created with `AdditionalBrowserArguments`
(`UserContentLockdown.BrowserArguments`, set in `UserContentWebEnvironment`):

```
--host-resolver-rules="MAP * ~NOTFOUND"
--proxy-server=http://folio-no-network.invalid:9 --proxy-bypass-list=<-loopback>
--webrtc-ip-handling-policy=disable_non_proxied_udp
```

The idea: nothing legitimate in this view needs Chromium's own network stack, because every request the view should make is
answered by the host through `WebResourceRequested`. So the arguments make Chromium's own connections fail, whatever starts
them, rather than listing features to turn off. That fails closed for paths nobody has listed yet (Reporting API and Network
Error Logging uploads from a proxied remote answer's headers, a `Link: rel=preconnect` header, future prefetch features).

Each argument was checked alone against the runtime above (one run each, remote content allowed):

- **`--host-resolver-rules="MAP * ~NOTFOUND"`** alone closed every TCP and QUIC path in the table: TURN over TCP,
  WebTransport, both preconnects and the speculation prefetch. The rule applies to IP literals as well as names, so no connect,
  handshake or DNS query starts. It did not close WebRTC UDP.
- **`--proxy-server=<unresolvable>` with `--proxy-bypass-list=<-loopback>`** alone closed the same set. `<-loopback>` removes
  Chromium's implicit rule that loopback and link-local addresses bypass the proxy. With both arguments the proxy's name is
  itself never resolved, so no DNS query leaves for it. It also replaces any system or PAC proxy configuration for this
  environment. It did not close WebRTC UDP.
- **`--webrtc-ip-handling-policy=disable_non_proxied_udp`** alone stopped all WebRTC UDP: no STUN, no TURN over UDP, and no
  host candidates (the page saw gathering complete with no candidate, so local addresses are not exposed either). TURN over TCP
  still connected directly without the proxy, which is why it is combined with the two above.

So every TCP/QUIC path is closed twice (resolver rule and dead proxy) and WebRTC UDP once.

Tried and **not** used:

- `--force-webrtc-ip-handling-policy=disable_non_proxied_udp` (Chrome's switch name): no effect in WebView2; STUN still left.
- `--disable-quic`: no effect on WebTransport (QUIC Initial packets still reached the listener). HTTP never uses Chromium's
  network stack here anyway, so it adds nothing.
- CSP `webrtc 'block'` (CSP Level 3 draft): ignored by this runtime; STUN still left. Not added to the policy.
- Page-side removal (an injected script deleting `RTCPeerConnection`, `WebTransport`): the view injects no script (ADR 0400),
  and a new realm (an iframe) restores the constructors. Not fail-closed.
- Enterprise policies (`WebRtcIPHandling`, `WebRtcUdpPortRange`): registry settings for every WebView2 app of the user or the
  machine. Out of scope (SPEC 9: nothing outside the repo and app data).

**Scope.** The arguments go on the user-content environment only. The app pages' environment (Monaco, the Markdown preview)
is unchanged: it runs no document script (the sanitizer strips `script` and `link`, the page CSP is `script-src 'self'`,
`connect-src 'self'`), so none of these paths can be started by a document there. The Explorer preview handler
(`Folio.PreviewHandler`) has its own environment with the same properties (`explorer-preview.html`: `script-src 'self'`,
`connect-src 'self'`, the same sanitized render as the editor's preview, every request but the app host and folder images
answered 403), so it is unchanged too. Printing HTML documents uses the
user-content environment and still works (`DocumentPrintingTests`).

**User data folder rule.** WebView2 refuses to create views from a second environment on the same user data folder with
different options (`ERROR_INVALID_STATE`, WebView2 process model docs). Only `UserContentWebEnvironment` uses
`WebView2\UserContent`, and it always passes the same arguments, so the rule holds. The test's control environment uses its
own temp folder.

## Folio for Mac: WebKit connects nowhere either (2026-12-26, folio-kgc.23)

WebKit gives an app neither a request filter nor command line arguments, and lets it answer only a scheme of its own. The Mac view
loads the document from `folio-user://<hash>.folio-user.invalid/<name>`, which stands for the `https` address of ADR 0401
(`UserContentWebKit`); every other rule of ADR 0400 to 0405 is Core's own and unchanged. Three locks keep a page off the network
(`UserContentWeb`):

1. **A content rule list** blocks every http, https, ws and wss request.
2. **The data store's proxy** is an address on this computer where nothing listens, with no failover. It holds for connections a rule list
   does not see, such as WebTransport, and stops name lookups with them.
3. **WebKit's own switch for peer connections** is off. They use neither rules nor proxy. Removing `RTCPeerConnection` with a script does
   not do: a frame can get a fresh one.

The switch (`_setPeerConnectionEnabled:`) is not public API. Folio reads it back; if a macOS lacks it or does not take the value, **scripts
stay off in every HTML file** and the view says so. The page's policy also names no remote address (`remoteReachesHost: false`), a fourth
gate that Folio does not rely on.

**Measured** on macOS 27.2 with a page that tries each path from the document, frames (`about:blank`, `srcdoc`, `blob:`, `data:`,
`javascript:`, sandboxed, nested) and workers, against local listeners and a control connection that shows they listen:

| Where | Without the locks | With them |
| --- | --- | --- |
| Folio for Mac | fetch, image, style import, font, video, beacon, event source, WebSocket, module preload, preconnect, worker fetch, WebTransport | nothing |
| A plain macOS `WKWebView` | the same, and WebRTC to STUN (UDP) and TURN (TCP) | nothing, and no name lookup |

In Folio for Mac, WebRTC reached no listener without the locks either, so there the switch is shown by reading it back only.

**Repeatable** since folio-kgc.24: `tools/mac/check-network.swift` runs `network-page.html` against the built app. The same page first runs in
a plain `WKWebView`, where all 28 probes must reach their listeners; in Folio none may. It asks for the end while frames are still being
refused, and fails when Folio does not end cleanly. It judges the locks and the page's policy together: with the three locks taken out only
`preconnect` got past the policy, with the policy opened too 12 probes did. It does not see name lookups.

**Differences from Windows:**

- Remote content cannot be loaded, because WebKit hands no remote request to the host's fetcher (ADR 0407). The view says that it blocked some.
- WebKit does not say whether a person followed a link. The view notes taps, clicks and keys itself (`InputWatch`); a link counts as the
  user's for one second after one.
- A script that never ends keeps its WebKit process at full load after the view is gone. When a page does not answer for 0.7 seconds
  before a reload, Folio makes a new view, and it ends the process of every view that goes away
  (`_killWebContentProcessAndResetState`, not public API; without it the process runs until Folio quits).
- `WKWebView.PageZoom` does not enlarge text in Mac Catalyst. The view zooms with CSS `zoom` on the root element and always sets
  `text-size-adjust: none` there, because WebKit otherwise undoes the zoom for text, as it does on an iPhone.
- WebKit shrinks a page that is wider than the view to fit it, down to about 0.8.
- A file field opens no file chooser: the view answers it with no files.
- The question before a web link opens has no default button, so Return does not open the link, and menu commands wait until it is answered.
- A page is not told that it is hidden (behind another tab, or in Raw), and its timers keep their pace.
- Storage of a page lasts until Folio quits. Printing and Copy as Rich Text of the view are not there yet.

macOS builds are signed and notarized, which allows the calls that are not public (ADR 0842). The iPhone and iPad companion is an App Store
app from the same project, where they are not allowed: there, scripts in HTML files must stay off, or another lock must be found.

## Consequences

- An HTML document can no longer reach this machine's loopback, the private network or the internet through WebRTC,
  WebTransport, preconnect, DNS prefetch or speculation-rules prefetch, with remote content blocked or allowed. Allowed remote
  content still loads, through the host's fetcher (ADR 0407).
- WebRTC does not work at all in the HTML view (no candidates, so no peer connection, not even on this machine). Accepted: a
  local preview has no use for it.
- Chromium's own background traffic in this environment (component updates, SmartScreen, tracking-prevention list updates)
  also fails. The view already turns reputation checking off (ADR 0400).
- **Single layer for WebRTC UDP.** Only the WebRTC policy switch closes it. The switch is not on Microsoft's list of WebView2
  browser flags (that page also says flags may change); if a future runtime stops honouring it, WebRTC UDP reopens. The
  runtime is evergreen, so this would happen on users' machines without a Folio release. `HtmlNetworkPathTests` fails in that
  case (it is the tripwire), but only when the tests run. Revisit if a supported WebView2 API for turning off WebRTC appears.
- The same applies to the other switches, each of which has a second layer.
- A user who sets `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS` (or the registry equivalent) can override these arguments for every
  WebView2 app; that is the user configuring their own machine and is outside the threat model.
- DNS prefetch is closed by construction (the resolver rule fails every lookup before any query), but no test observes DNS.
  The Reporting API, Network Error Logging and `Link` header preconnects from proxied remote answers are also covered by
  construction and not tested one by one.

## Tests

`tests/Folio.App.Wpf.Tests/HtmlNetworkPathTests.cs` (real WebView2, off-screen non-activating window, temp data folders):

- `No_path_outside_the_request_filter_reaches_a_local_listener(remoteAllowed: false|true)`: one listener per path (UDP sockets
  for STUN, TURN-UDP and WebTransport; TCP listeners for TURN-TCP, both preconnects, WebSocket, beacon, keepalive and the
  speculation prefetch). No listener may see a connection or datagram within the probes' time plus 2 s. The page must not report
  an open WebSocket, a ready WebTransport or a server-reflexive or relay candidate, and the filter must have refused the beacon
  and the keepalive fetch. Failed before this change (the listeners above were reached), passes after.
- `Control_without_the_browser_arguments_the_probes_reach_their_listeners`: the same document in the same view, in an
  environment without the arguments. Every path that was open must reach its listener, which proves the probes and listeners
  would see traffic.

## References

- WebView2: `CoreWebView2EnvironmentOptions.AdditionalBrowserArguments`; "Available WebView2 browser flags" (lists
  `proxy-server`, `proxy-bypass-list`; updated 2026-10-13); process model ("Multiple environment objects").
- Chromium: proxy bypass rules (`<-loopback>`), host resolver rules (`MAP pattern ~NOTFOUND`), WebRTC IP handling policies.
- ADR 0400, 0403, 0404, 0407; ARCHITECTURE 5.5; SPEC 5.6.
