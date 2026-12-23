# 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places

- **Status:** Accepted (revisit); amended by [ADR 0310](0310-chart-data-files-through-a-bridge-request.md): when remote content is allowed, chart data may also be remote, fetched by the host (public addresses only), never by the page; amended 2026-12-10 by [ADR 0407](0407-remote-content-public-addresses-through-a-host-proxy.md): allowed remote images are fetched by the host and reach public addresses only
- **Date:** 2026-12-10
- **Task:** folio-7aq.5

## Context

SPEC: remote images in a Markdown preview are blocked by default, with a one-click "load remote content"
for the document. A remote image is a tracking beacon and an exfiltration channel (a URL can carry data
the document's author wants out). The settings schema already has `markdown.allowRemoteContent` (M1,
with the settings window checkbox).

## Decision

- **Page:** an http/https image is left without `src` (`data-folio-remote-src` keeps it) unless the
  policy's `remoteAllowed` is true; then it loads as https. A sticky bar above the document says "Remote
  content is blocked (N remote images)." with a "Load for this document" button. The button sends
  `content.requestRemote {docId}`; the host answers `{allowed}` after sending the new policy as
  `content.policy`, so the page re-renders with images. A refusal or failure is shown in the bar. Only
  `img` is remote-capable: no remote CSS (style filter), media, frames or fonts.
- **Host:** the tab's `RemoteContentAllowed` (session only, not persisted) or the global setting makes
  `RemoteAllowed` true. Turning the setting off blocks again (`content.policy` sent to every open page).
- **Network:** the request filter lets a remote request through only when the policy allows it, it is in
  the `Image` context, it is http/https with a DNS or IP host, has no user name and is not a Folio host
  (`AppPagePolicy.IsAllowedRequest(uri, isImage, allowed)`); everything else stays 403. The page CSP
  (`img-src ... https:`, `connect-src 'self'`) stops non-image requests before the filter.

## Consequences

- Three independent gates: the page's URL policy, the CSP, and the host filter (which the page cannot
  influence). Tested: Playwright (no request until Load, then the image loads; a refused Load keeps it
  blocked), App.Wpf `ContentPolicyTests` (the real filter blocks, then passes only image requests, then
  blocks again), ViewModels `BridgeSessionContentTests` (setting, Load, policy before the answer).
- **Known limit (closed 2026-12-10 by ADR 0407):** when remote content was allowed, loopback and private-network
  addresses were allowed too (`http://127.0.0.1/...`, `http://192.168.x.x/...`).
- Addendum 2026-12-23 (folio-s58): the bar also appears when the data of a chart (ADR 0310) was left out only because remote
  content is blocked, and counts it: "Remote content is blocked (1 remote image, data of 2 charts)."
- The bar's text differs slightly from the brief ("Remote content is blocked (1 remote image)." plus
  the button "Load for this document").

## Amendment 2026-12-10 (ADR 0407; folio-nbp, folio-s47)

- The filter no longer passes an allowed remote image to Chromium's network stack. It answers it with what the host
  fetched (`RemoteContentProxies.Images`): GET only; the name resolved in the host with a 5 s timeout; only public
  addresses that are not this machine's (loopback, private, link-local, CGNAT, unique-local, IPv4-mapped and similar forms
  refused); the connection made to exactly the address that was checked, so DNS rebinding cannot redirect it; redirects
  followed by the host with each hop checked; 20 MiB; 20 s; no cookies. A refusal is answered 403 and reported as
  `RemoteImageRefused`.
- `AppPagePolicy.IsRemoteImageUri` uses the shared rule (`RemoteAddressPolicy.CheckUrl`): private literals in any spelling,
  `localhost`, `.local`, `home.arpa`, `.internal` and single-label names are refused by the filter before any fetch.
- Remote images and chart data (ADR 0310) now follow the same address rule.
