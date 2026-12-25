# 0293. Mermaid diagrams take their colours from `--folio-md-*` and are drawn again on a theme change

- **Status:** Accepted (revisit)
- **Amended by:** ADR 0883 (Mermaid 13)
- **Date:** 2026-12-10
- **Task:** folio-7aq.7

## Context

The preview's colours are the `--folio-md-*` variables, one set per theme (ADR 0270, 0274), and a theme switch
restyles the preview in place. Mermaid bakes colours into its SVG (attributes and the diagram's stylesheet) from
its theme variables at render time, so a diagram drawn in light stays light after a switch unless it is drawn again.

## Decision

- **Palette:** `paletteAt` reads the computed `--folio-md-{bg,fg,muted,border,pre-bg,stripe,link,note,tip,
  important,warning,caution,error,font}` at the block (so a user stylesheet's overrides count, ADR 0271) and the
  theme from `data-folio-theme`. `normalizePalette` keeps only hex colours and plain font stacks; anything else
  falls back to the theme's built-in values, so no user CSS text reaches Mermaid.
- **Theme variables:** Mermaid's `base` theme with variables derived from the palette (`themeVariables`): text in
  `fg`, node fills as the alert accents mixed into `bg` (12% light, 22% dark), accent borders, `muted` lines, pie /
  cScale / git series from the accents, XY chart series in the accents themselves. High contrast: black fills, white
  text, borders and lines, series in the high-contrast accents.
- **Re-render:** `PageBlockRenderer.themed` marks kinds that bake colours. `AsyncBlockHost.rerenderThemed` mounts
  every finished block of such kinds again (error boxes and pending blocks are left alone);
  `LivePreview.refreshThemedBlocks` runs it and keeps the page's render state `pending` until it settles (no new
  `render.completed`: the document version did not change). `main.ts` calls it from a `MutationObserver` on
  `data-folio-theme` and after a new user stylesheet. The cache key includes the palette, so switching back costs
  nothing. While a diagram is redrawn the old one stays visible (no flash of the source).
- **Tested:** Playwright switches light, dark, high contrast and back, and checks the set of colours in the
  diagrams equals a fresh render in that theme (no stale colour), and that node text uses the preview's text colour.

## Consequences

- A theme switch costs one render per distinct diagram the first time (tens of ms each, ADR 0290).
- A document's own theme settings are ignored (ADR 0292).
