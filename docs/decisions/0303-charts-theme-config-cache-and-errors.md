# 0303. Charts: theme config, caching, errors

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.8

## Decision

- Theme: the page reads the computed `--folio-md-fg|muted|border|font` and the scheme and sends a
  `ChartTheme` with each request. Palettes: light tableau10, dark lightened, high contrast saturated. The
  spec's own config wins over the theme config; if the author sets a `background` the light colours are
  used so text stays legible on it.
- Cache: page-side LRU of 32 entries, key = theme + language + source, with in-flight dedupe.
- Errors: an invalid spec, refused load, runtime error, budget stop or oversize result is an inline error
  box (`showBlockError`), counted in `render.completed.blockErrors`; neighbouring charts still render.
