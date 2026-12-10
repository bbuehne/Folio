# 0304. Charts: license closure and the d3-delaunay stub

- **Status:** Accepted (revisit); the d3-delaunay stub part is superseded by [0306](0306-charts-voronoi-enabled-unlicense-accepted.md) (folio-7aq.22)
- **Date:** 2026-12-10
- **Task:** folio-7aq.8

## Decision

The shipped closure of `vega` 6.4.0, `vega-lite` 6.5.0 and `vega-interpreter` 2.3.2 is 53 packages:
BSD-3-Clause (vega-*, d3-ease) and ISC (d3-*, topojson-client, internmap). The vite `vegaNotices()` plugin
writes `licenses/vega/NOTICES.txt` from the worker bundle's module ids and fails the build on any license
outside the allowlist.

`d3-delaunay` 6.0.6 inlines `robust-predicates`, licensed **Unlicense** (a public-domain dedication, not
on the allowlist). The chart worker therefore builds with the vite plugin `noDelaunay`, which stubs
`d3-delaunay` for `vega-voronoi`: the `voronoi` transform throws a clear error (an inline error box) and
nothing else is affected.

**Real fix, owner decision:** accept the Unlicense and delete the plugin. Until then this limitation is
documented here and in `THIRD_PARTY_NOTICES.md`. CLI-only packages (yargs, commander) are not bundled;
`tslib` (0BSD) is not shipped.
