# 0333. Map chunk: topojson-client, lazy loading and the license closure

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.9

## Context

TopoJSON needs arc decoding (delta-encoded, quantized, shared arcs walked forwards or reversed). topojson-client 3.1.0
(ISC, Mike Bostock) is the reference decoder. It was already in the lockfile as a dependency of vega (inside the chart
worker), but not on the page.

## Decision

- topojson-client 3.1.0 is a direct dependency, pinned exactly. Only `feature(topology, object)` is used, on input
  checked first (ADR 0331). `src/render/topojson-client.d.ts` declares that one function (the package ships no types).
- `mapDraw.ts` and topojson-client form one lazy chunk (`assets/mapDraw-*.js`, about 11 KB), loaded by
  `import('./mapDraw')` on the first map. A document without a map never requests it (Playwright checks it).
- The license travels with the bundle: `renderNotices` in `vite.config.ts` ships
  `licenses/topojson-client/LICENSE.txt`, and a new build check, `mapClosure`, fails the build if the map chunk is
  missing, lands in the entry chunk, or bundles any package other than topojson-client. A future dependency of the
  map code therefore cannot ship without a notice. topojson-client's own dependency, commander (MIT), serves only its
  command-line tools and is not bundled.
- THIRD_PARTY_NOTICES.md has a row for it.

## Consequences

Two copies of topojson-client ship (the chart worker's, inside Vega's notices, and the map chunk's). They are the same
version and about 3 KB each, so sharing them is not worth a cross-bundle dependency.
