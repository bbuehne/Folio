# 0234. Remote images: blocked by default, a per-document bar, a global setting, enforced in three places

- **Status:** Accepted (revisit); amended by [ADR 0310](0310-chart-data-files-through-a-bridge-request.md): when remote content is allowed, chart data may also be remote, fetched by the host (public addresses only), never by the page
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
- **Known limit:** when remote content is allowed, loopback and private-network addresses are allowed
  too (`http://127.0.0.1/...`, `http://192.168.x.x/...`). An allowed image request to a local service is
  a GET with no readable response; revisit (block private ranges) if that proves to matter.
- The bar's text differs slightly from the brief ("Remote content is blocked (1 remote image)." plus
  the button "Load for this document").
