# 0876. Maps follow shapes across the antimeridian, and cut them only on a map of the whole world

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-56l

## Context

Longitude 180 and -180 are the same line. A shape that crosses it has neighbours such as 179 and -179, and read as plain
numbers it runs the long way round the world, so the map showed a strip from edge to edge. RFC 7946 section 3.1.9 says that
such shapes SHOULD be cut at the line, but many files and most hand-written ones are not. Shapes that are cut as the RFC asks
stood at opposite edges of a map of the whole world, with nothing between them.

## Decision

`src/render/mapSeam.ts` makes the longitudes continuous before the map is projected (ADR 0331):

- **Follow.** A step of more than 180 degrees between two neighbours goes the short way. A step of exactly 360 along one latitude
  stays as written: it is the edge of a world-wide box, or the equator as one line. A ring round a pole is closed along
  the pole. A hole goes to the same side as its polygon.
- **Gather.** When something touches or crosses the line and all shapes fit within half the world, they move next to each
  other. Halves that were cut at the line stand together again.
- **Cut.** Otherwise, when the shapes would be wider than one world, whatever leaves [-180, 180] is cut there and continues at
  the other edge.
- A map with nothing at the line is drawn as before, also when a Pacific view would be narrower (New York and Tokyo).

Parsing and drawing stay on the page's main thread.

## Consequences

- A shape that is meant to be more than 180 degrees wide needs a position in between, for example a box from -100 to 100 with
  corners only. Nothing in the file tells the two readings apart; the short way is what a crossing shape means.
- A track that has the same place twice, at exactly 180 and at exactly -180, is drawn across the map: that step is one along a latitude.
- Two halves that stand together keep the edge along the line where they were cut.
- Measured on the owner's PC with the largest maps the limits allow (199,000 positions, 2026-12-23): in Node, 16 to 56 ms to
  parse and 26 to 104 ms to draw; in Edge, one pause of 76 ms with 100 areas and of 366 ms with 19,000 areas. Most of the
  longer pause is the browser adding the shapes to the page, which a worker cannot take over, so there is no worker (folio-4y5).

## Platforms

- **Logic:** the web layer, without the DOM.
- **Platform services:** none.
- **macOS, iOS companion, Linux:** same.
- **Data and protocol:** none.
- **Web layer:** plain computation; nothing specific to WebView2.

## Alternatives considered

- **Always cut at the line:** a small shape at the line would still be shown as two specks at the edges of the world.
- **Always centre on the narrowest view:** maps of the world's cities would turn to the Pacific without need.
- **A geographic library (d3-geo):** its great-circle model would redraw every shape, for one rule.

## References

- ADR 0330, 0331, 0332; folio-56l, folio-4y5.
- RFC 7946, sections 3.1.1 and 3.1.9: https://www.rfc-editor.org/rfc/rfc7946
