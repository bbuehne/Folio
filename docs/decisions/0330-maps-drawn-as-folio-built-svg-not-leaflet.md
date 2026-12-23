# 0330. Maps: GeoJSON/TopoJSON fences drawn as Folio-built SVG, not with Leaflet

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.9
- **Update (2026-12-23):** maps show the land (ADR 0878), and shapes that cross the antimeridian are drawn whole (ADR 0876).

## Context

SPEC 4.1 asks for GitHub-style ```` ```geojson ```` / ```` ```topojson ```` map fences "(Leaflet, offline tiles not
required; show shapes on a blank or simple basemap)". SPEC 1-3 forbid CDNs and any network use by the page, and every
async block must pass its scope allowlist three times (worker, `patch.ts`, scoped DOMPurify; ADR 0230, 0260).

Leaflet 1.9.4 (BSD-2-Clause, latest stable; 2.0 is in beta) was checked against that model:

- Leaflet builds a live DOM it keeps references to: map panes and markers moved by inline `transform:
  translate3d(...)` styles, zoom controls that are `<a href="#">`, an attribution control with a link to
  leafletjs.com, marker `<img>` elements whose default icon URL 1.x guesses from the stylesheet's path. Folio's
  barrier is "build in an inert document, sanitize, then adopt". Leaflet's DOM cannot be built that way, and
  sanitizing it after the fact (removing the links, the inline styles, the image) breaks Leaflet.
- Without tiles, what Leaflet adds over a static drawing is pan/zoom. Pan/zoom inside a scrolling preview needs wheel
  and keyboard handling (trap risks, focus order) and its animations make render-complete and snapshots
  nondeterministic.
- About 150 KB of JS plus CSS, for fitting bounds and drawing paths, which takes about 400 lines here.

## Decision

Maps are drawn by Folio itself (`src/render/mapDraw.ts`, `map.ts`): the fence is parsed and checked, projected with
spherical Web Mercator (GitHub's map view uses it), fitted to its bounds in a 640 px wide frame (height 200 to 440 px)
on a graticule as the "simple basemap", and built as SVG with `createElementNS` in an inert document. That SVG goes
through the map scope allowlist (ADR 0332) and the scoped DOMPurify pass before it enters the page. Leaflet is not a
dependency.

Like Mermaid and Vega, the worker only leaves a `map` scope root with the fence text. The page renderer lazily loads the
drawing chunk on the first map. `AsyncBlockHost` holds `render.completed` until the map settles, and failures become
inline error boxes counted in `blockErrors`. Colours are CSS classes painted from `--folio-md-*`, so the renderer is not
`themed`: a theme change restyles the map in place without drawing it again.

## Consequences

- No pan/zoom, no tiles, no popups (ADR 0331). A map is a picture of the shapes, which is what the SPEC's
  "blank or simple basemap" allows.
- No coastlines or place names under the shapes. Shipping an offline world outline (Natural Earth is public domain)
  would add about 100 KB or more and is a possible follow-up.
- Antimeridian-crossing shapes are not split: a shape spanning 179E to 179W is fitted the long way round.

## Revisit

If pan/zoom or a real basemap becomes a requirement, run Leaflet (or MapLibre) in an isolated, sandboxed frame without
the bridge (like user HTML, ADR 0021), fed the parsed GeoJSON, rather than in the preview's DOM.
