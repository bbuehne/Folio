# 0021. Remote content in user HTML: blocked by default, one-click allow per document

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 4.1 blocks remote images in Markdown by default, with a one-click "load
remote content for this document" bar and a global setting. SPEC 5.6 (user
HTML) enables scripts by default because agent-generated reports need JS for
charts, but says nothing about network access. Many such reports load chart
libraries from CDNs, so blocking network makes them render without charts.
Allowing it lets any opened HTML file make network requests (tracking pixels,
data exfiltration of what the page can read).

## Decision

- User HTML in the user-content environment (ADR 0020) gets the same policy as
  Markdown: remote requests are **blocked by default**, and the same bar offers
  "Load remote content for this document". The global setting from SPEC 4.1
  applies to both.
- Blocking is done in the host with a `WebResourceRequested` filter on all
  requests; virtual-host URLs do not raise that event, so local files from the
  document folder still load.
- Revisit after real use: if most agent reports need CDNs, consider a separate
  default for HTML, or remembering "allowed" per folder.

## Consequences

- Opening an untrusted HTML file makes no network requests until the user
  allows it. Consistent with Markdown.
- CDN-based reports show a bar and broken charts until the user clicks once;
  this is the cost the owner should review.
- folio-7kw.6 tests both states.

## Alternatives considered

- **Allow network by default for HTML:** best out-of-box rendering of agent
  reports; weaker privacy, inconsistent with Markdown.
- **Allow only well-known CDNs:** an allow-list to maintain and still a leak path.

## References

- SPEC 4.1, 5.6
- ARCHITECTURE 5.1 (Network row), section 11 item 8; ADR 0020
- Beads: folio-7kw.6, folio-7aq.5 (Markdown remote-content bar)
- WebResourceRequested and virtual hosts: https://learn.microsoft.com/en-us/microsoft-edge/webview2/how-to/webresourcerequested
- AddWebResourceRequestedFilter: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.addwebresourcerequestedfilter
