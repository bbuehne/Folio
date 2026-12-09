# render

Turns hast from `src/markdown` into DOM, sanitizes it with DOMPurify, and runs the async blocks (KaTeX, Mermaid, Vega, Shiki, Leaflet). Also hosts the render-complete tracker that drives the signal in `src/renderState.ts` (ARCHITECTURE 3.1, 10.1).

Built by Beads tasks `folio-7aq.4` (pipeline) and `folio-7aq.18` (render-complete signal and Playwright snapshots).
