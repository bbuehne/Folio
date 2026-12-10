# 0300. Charts: rendered to SVG in a chart worker, sanitized on the page, JSON specs only

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.8

## Context

SPEC 4.1: `vega` and `vega-lite` fences render as charts. Vega renders without a DOM, but its bundle is
about 770 KB (vega 513 KB, vega-lite 254 KB), too large for the Markdown render worker every preview uses,
and its SVG output is not covered by the general allowlist.

## Decision

- The Markdown worker only emits a scope root `div.folio-vega[data-folio-block=vega][data-folio-lang]`
  holding a hidden `pre.folio-vega-source` with the spec text (ADR 0260 seam, kind `vega`).
- The page renderer (`render/vega.ts`, `VegaBlocks`) sends the spec to a dedicated chart Web Worker
  (`vegaWorker.ts`, a lazy chunk) that renders an SVG string with a Vega `View` (`renderer: 'none'`,
  `toSVG`). The page parses the string as XML in an inert document, unwraps `<a>`, sanitizes it under the
  `vega` scope (ADR 0302), prefixes ids per chart and inserts it.
- SVG, not canvas: axis titles and labels stay in the accessibility tree and scale with zoom.
- Specs are **JSON only**. YAML and JSON5 were rejected: an extra parser in the shipped closure for little
  gain. A non-JSON fence is an inline error box saying so.
- A change of `data-folio-theme` re-renders charts, because SVG attributes cannot use CSS variables (ADR 0303).
- The chart worker has a sequential queue and a 6 s budget per render; past it the worker is terminated and
  respawned and the block becomes an error box (the seam's 10 s timeout applies on top).
- Caps: spec 1 MiB, SVG 8 MB, chart dimension 10,000 px.
- No interaction, tooltips or links (static SVG): ADR 0305.

## Consequences

Typing never waits on Vega; the chunks load only when a chart appears (five charts including worker start
and chunk load: 382 to 409 ms in the e2e). `vega-embed` and `vega-tooltip` are not used.
