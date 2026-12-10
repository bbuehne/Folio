# 0310. Chart data next to the document: read by the host through a bridge request, not fetched by the page

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.20
- **Supersedes:** the relative-data part of ADR 0305; amends ADR 0301 (the loader)

## Context

SPEC 4.1: Vega and Vega-Lite "data may be inline or a relative file path next to the document". folio-7aq.8 refused every
`data.url` (ADR 0305), so the relative-data charts of `fixtures/markdown/kitchen-sink.md`, `vega.md` and `vega-lite.md`
showed error boxes. The GeoJSON/TopoJSON map fences (folio-7aq.9) will need the same thing.

Two ways for the page to reach a data file:

1. **The request filter** (as images, ADR 0233): let the chart worker `fetch` from `https://doc-<hash>.folio.invalid/`,
   answered by `RequestBlocker` for a Fetch/XHR resource context. This needs `connect-src` in the page CSP to name the
   document hosts (a wildcard `https://*.folio.invalid` in practice, since the host changes per folder and the CSP is a
   static meta tag), makes the response readable by page script, and gives the worker real network reach that only the
   host filter then limits.
2. **A bridge request:** the page asks the host for the text; the host reads the file.

ADR 0022 (M0) already chose the bridge for this, as a planned `fs.readRelative {docId, path, as}`; this ADR builds it and
records what changed from that plan.

## Decision

**A bridge request, `content.readData {docId, url} -> {text}`** (the planned `fs.readRelative` of ADR 0022, renamed into
the `content.*` family because it follows the document's content policy and also serves remote data; text only, since
every Vega text format and GeoJSON/TopoJSON are text) (W->H, M2, timeout 30 s; generated through
`gen:bridge`, goldens in `tests/bridge-contract/valid/`). The page CSP is unchanged (`connect-src 'self'`), and the chart
worker still has no network access for data: its Vega loader turns a `data.url` into a `load` message to the page, and the
page answers it.

Three gates, each on its own:

1. **Page rules** (`src/render/chartData.ts`, DOM-free, usable by maps): `decideDataUrl(url, policy)`.
   - A relative URL is resolved with the URL parser exactly as an image (`urlPolicy.ts`): a result that climbs out of the
     folder (`../`, `%2e%2e/`, backslashes), a root-absolute path, an encoded `/`, `\` or NUL, and every relative URL of an
     untitled document (no `resourceBase`) are refused. Query and fragment are dropped. The extension must be one of
     `.csv .tsv .json .geojson .topojson`. What is sent is the percent-encoded path relative to the folder.
   - An http or https URL (or scheme-relative `//host`) is remote: refused unless the document's policy has
     `remoteAllowed` (the per-document "Load" or the setting, ADR 0234); never with credentials or to a Folio host.
   - Everything else (`javascript:`, `data:`, `file:`, `blob:`, drive paths...) is refused.
   - `createDataReader` (one per chart render) adds a rule only the page can apply: once a render read a local file it may
     not load remote data, so a spec cannot compute a remote URL from a local file's content (Vega allows
     `"url": {"signal": ...}`) and send that content away.
2. **Host, `BridgeSession.ReadDataAsync`**, under the policy the page was given (`_policy`, applied to the web host before
   the page learns it): the document id must match; an `http:`/`https:` URL needs `RemoteAllowed` and a fetcher; anything
   else needs the document folder and goes to Core.
3. **Core.**
   - `Folio.Core.Preview.DocumentDataFiles.ReadTextAsync(folder, relativePath)`: the ADR 0233 rules, shared with images
     through `DocumentFolderFiles.ResolveEncodedPath`: every segment a plain name (no `..`, `.`, empty, trailing dot or
     space, `:` so no drive or alternate data stream, no device name such as `CON.csv`, no invalid character), the full
     path inside the folder, no reparse point (symbolic link, junction) on the way, no leading `/`, query, fragment or
     backslash. **Cap: 20 MiB** (checked on the length and again while reading, in case the file grows). Opened read-only
     with `FileShare.ReadWrite | FileShare.Delete`, so an agent rewriting or atomically replacing the file is never
     blocked. Decoded by byte order mark (UTF-8, UTF-16, UTF-32), else UTF-8 with U+FFFD for invalid bytes.
   - `Folio.Core.Preview.RemoteDataFetcher` (owned by the shell, `EditorHostContext.RemoteData`): GET over http(s) only.
     Unlike a remote image (ADR 0234), the response is readable, so: a `SocketsHttpHandler` whose `ConnectCallback`
     resolves the name itself and connects only to **public addresses** (loopback, private, link-local, CGNAT, multicast,
     reserved, documentation and NAT64-of-private ranges are refused, on every connection, so redirects and DNS rebinding
     cannot reach a local service); no proxy (a proxy would connect for us and bypass that check), no cookies, no
     credentials; at most 3 redirects (never https to http); 20 MiB; 8 s.
   - Failures map to `not_found`, `too_large` and `forbidden`, with a reason the chart's error box shows
     ("Folio cannot load data from data/x.csv: no such file next to the document.").

The Vega side (`vegaRender.ts`, `vegaWorker.ts`, `vegaBackend.ts`, `vega.ts`):

- `chartLoader(load)` replaces the refusing loader: `load` goes to the given function for text and JSON responses (binary
  formats such as Arrow are refused); `http`, `file` and `sanitize` stay refusing (images and links still never load).
  Vega only logs a failed load, so the loader records each failure and the logger turns "Loading failed" into the
  loader's own message; "Data ingestion failed" (unparseable data) is an error too, not a silently empty chart.
- The chart worker's 6 s budget is **paused while it waits for data**, so it measures Vega's own work; the bridge request
  and the block host's 10 s timeout bound the read.
- A chart whose render read (or tried to read) data is **not cached**: its result depends on files that change without
  the spec changing.

**Data changes.** Data files are **not watched**. A chart reads its data each time its block is drawn: when the spec text
changes, when the document is opened or reloaded, and on a theme change. A change of only the data file shows on the
next of those, not by itself; an edit elsewhere in the document keeps the chart element (keyed patching) and so does not
re-read it. Also a content-policy change (Save As from untitled, "Load" for remote) does not redraw a chart that is
already an error box. Recorded as follow-ups (watch the data files a preview read and redraw those charts; redraw data
charts on a policy change).

## Consequences

- The relative-data charts of the fixtures render in the app. `preview.spec.ts` expects for kitchen-sink only the
  deliberately broken Mermaid block (`blockErrors: 1`); its fake host answers `content.readData`.
- Each read crosses the bridge as text (chunked above 1 MiB, ADR 0045); a 20 MiB file is about 160 chunks. Large data
  may still hit the block host's 10 s timeout; that is an inline error box, not a hang.
- Tests: Core `DocumentDataFilesTests` (traversal, absolute, UNC, junction via `mklink /J` so it always runs, ADS,
  device names, extensions, cap, missing, a file another handle is writing), `RemoteDataFetcherTests` (URL rules, the
  address ranges, loopback refused before a byte is sent, a redirect to a non-allowed address refused at connect time,
  charset, 404, oversize, timeout; a loopback server stands in for the network with a test-only address rule);
  ViewModels `BridgeSessionContentTests` (folder only, untitled, remote only when allowed and never local, no fetcher);
  Vitest `chartData.node.test.ts` (the URL rules, the reader, real Vega and Vega-Lite renders through the loader, signal
  URLs) and `vega.test.ts` (no caching, error boxes, markup inside data stays text); two new XSS corpus cases; Playwright
  `charts.spec.ts` and `preview.spec.ts`; App.Wpf `TabEditorTests` (a real tab: `data.csv` renders, `../outside.csv` is
  an error box although the file exists).
- Revisit if: maps need binary data, a CSP-level route becomes preferable, or watching data files is wanted.

## Amendment 2026-12-10 (ADR 0407; folio-s47)

`RemoteDataFetcher` now uses the shared rule of ADR 0407 (`Folio.Core.Net.RemoteAddressGuard`) instead of its own copy:
the same resolve-check-connect callback, plus a 5 s bound on name resolution, this machine's own addresses refused, the
extended IPv6 ranges (only `2000::/3`, 6to4 judged by its IPv4 address), and `.local`, `home.arpa`, `.internal` and
single-label names refused before any lookup. Remote images (ADR 0234) and HTML view requests (ADR 0404) follow the same rule.
