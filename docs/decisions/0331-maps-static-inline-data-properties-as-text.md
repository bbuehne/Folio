# 0331. Maps: static, inline data only, properties as plain text, checked input with limits

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.9
- **Update (2026-12-23):** shapes at the antimeridian and the measured cost of large maps: ADR 0876.

## Context

A map fence is document content an agent may write. Its `properties` are arbitrary JSON. GitHub's map fences hold
their data inline and cannot name a file (checked against GitHub's "Creating diagrams" documentation: the fence *is*
the GeoJSON/TopoJSON). Vega charts can read relative data files (ADR 0310).

## Decision

- **Inline only.** A fence holds the data. There is no data-file reference, so maps never call `createDataReader` /
  `content.readData`. A fence whose text is not JSON is an error box, not a file name.
- **Nothing is fetched.** No tiles, no icons, no fonts. The SVG has no URL attribute at all (ADR 0332).
- **Properties are text.** A feature's `properties` become the text of an SVG `<title>` (the browser's hover tooltip):
  one `key: value` line per entry, at most 12 entries, keys clipped to 80 and values to 200 characters, control and
  line-separator characters replaced by spaces, nested values as JSON text. The text is set with `textContent`, never
  parsed. `name` (or `title`) also feeds the accessible label. Nothing in `properties` becomes a link, an image, a
  colour or a style (GitHub's simplestyle colours are not supported).
- **Static.** No pan/zoom, no wheel or keyboard handling, nothing focusable: the wheel over a map scrolls the page
  (Playwright checks it). Accessibility: the `svg` is `role="img"` with an `aria-label` such as "Map of 3 features:
  1 area, 1 line, 1 point. Dallas; A rough box; A line" (names capped at 400 characters), which UI Automation exposes as
  a named image (FlaUI checks it).
- **Checked input.** RFC 7946 shapes: Feature, FeatureCollection, the seven geometry types, `geometry: null` skipped.
  A position is 2 to 4 finite numbers with longitude in [-360, 360] and latitude in [-90, 90] (a hostile `1e308` is an
  error, not a drawing). A ring needs 3 positions and is closed when drawn, a line needs 2. TopoJSON is checked before
  topojson-client sees it: object types, integer arc indices in range, a two-number `transform`, numeric arc positions.
  Only `type`, `arcs` and `transform` are passed on. Own properties only (`Object.hasOwn`), so `__proto__` and
  `constructor` keys are plain data.
- **Limits** (`MAP_LIMITS`): 5 million characters of fence text, 200,000 positions, 20,000 features, GeometryCollections
  nested 8 deep, 1,000 topology objects. Above them the map is an error box saying it is too large.
- **Errors** are reader-facing messages ("The position [500,0] is outside the longitude/latitude range; ...") shown in
  the inline error box ("Map error").

## Consequences

Parsing and drawing run on the page's main thread after the chunk loads. A map at the position limit takes on the order
of 100 ms (not measured at the limit; the fixtures take a few ms). Moving `parseMap`/`drawMap` into a worker would
take that off the main thread if large maps turn out to be common.
