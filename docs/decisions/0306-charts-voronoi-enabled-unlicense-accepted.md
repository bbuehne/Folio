# 0306. Charts: voronoi enabled, robust-predicates (Unlicense) accepted

- **Status:** Accepted
- **Date:** 2026-12-10
- **Task:** folio-7aq.22
- **Supersedes:** the d3-delaunay stub part of [0304](0304-charts-license-closure-and-delaunay-stub.md)

## Context

ADR 0304 stubbed `d3-delaunay` in the chart worker. Its published `.mjs` inlines `delaunator` (ISC), which
inlines `robust-predicates`, licensed Unlicense. The Unlicense is a public-domain dedication. It is not on the
allowlist in CLAUDE.md, so Vega's `voronoi` transform showed an error box.

## Decision

The owner accepted the Unlicense for `robust-predicates` on 2026-12-10 (docket q10: "Accept Unlicense, enable
voronoi").

- The `noDelaunay` vite plugin is deleted. The chart worker bundles the real `d3-delaunay` 6.0.6.
- `vegaNotices()` accepts that license only for that exact package and version: `VEGA_ACCEPTED` holds
  `robust-predicates@3.0.3 → Unlicense`. Any other Unlicense package, or a new version of this one, still fails
  the build until it is accepted again.
- Packages inlined in another package's bundle never appear in the module list. `VEGA_INLINED` names them:
  `d3-delaunay@6.0.6 → delaunator → robust-predicates`. Their license texts are shipped in
  `licenses/vega/NOTICES.txt` and checked like the rest.

## Consequences

- Vega specs with a `voronoi` transform draw their cells. A Playwright test in `charts.spec.ts` checks this:
  4 cells, no error box, `blockErrors: 0`, and the chart worker runs under a CSP without `unsafe-eval`.
- The general license allowlist is unchanged.
