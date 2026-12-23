# 0878. Maps show the land under the shapes, from data that ships with Folio

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-fms
- **Amends:** [ADR 0330](0330-maps-drawn-as-folio-built-svg-not-leaflet.md) (basemap: a graticule only), [ADR 0333](0333-map-chunk-topojson-client-and-license-closure.md) (packages of the map chunk)

## Context

A map showed its shapes on lines of longitude and latitude. Without a coast, a reader cannot tell where a point is. ADR 0330 named
an outline from Natural Earth as a possible follow-up. Maps may fetch nothing (ADR 0331).

## Decision

- **Data:** `land-50m.json` of the npm package `world-atlas` 2.0.2 (ISC), made from Natural Earth's land at 1:50 million (public
  domain). It is bundled into the lazily loaded map chunk, so nothing is fetched and a document without a map does not load it.
- **When:** the view is at least 3 degrees wide or high. In a smaller view the simplified coast is visibly off, and a wrong coast is worse
  than none.
- **Drawing** (`src/render/mapLand.ts`): the land is cut at the frame, points less than a pixel apart are left out, and the result is
  one path under the graticule. It follows the coast across the antimeridian (ADR 0876) and continues at both edges of a world map.
- **Scope:** the class `folio-map-land` joins the allowlist (ADR 0332). Path data keeps its grammar.
- **Look:** a faint grey fill with a thin line, from the theme's colours. With forced colours only the line is drawn.

## Consequences

- The map chunk grows by the 545 KB of data, to 561 KB (186 KB compressed).
- Measured on the owner's PC (Node, 2026-12-23): the first map with land takes about 40 ms more, once; later ones 7 ms for the
  world and 1 to 2 ms for a continent. A map of the world carries about 100 KB of path data, which an exported HTML file also gets.
- No borders, rivers, lakes or names.
- The tint is too faint for the picture tests' tolerance, so `maps.spec.ts` checks that the land is there.

## Platforms

- **Logic:** the web layer, without the DOM.
- **Platform services:** none.
- **macOS, iOS companion, Linux:** same.
- **Data and protocol:** none.
- **Web layer:** nothing specific to WebView2.

## Alternatives considered

- **1:110 million (55 KB):** its coast is off by tens of kilometres, so it would suit only maps of a continent or more.
- **1:10 million (3 MB):** too large for what a 640 px wide picture shows.
- **Country borders:** 200 KB more, and borders are disputed in places. Folio would have to take a side.

## References

- ADR 0330 to 0333, 0876; folio-fms.
- https://github.com/topojson/world-atlas, https://www.naturalearthdata.com/about/terms-of-use/
