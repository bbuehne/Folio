# 0320. Render-complete waits for the images of the render

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.18

## Context

ARCHITECTURE 10.1 lists `img` load/error among the things render-complete covers, but only math, code, Mermaid and
Vega blocks were awaited. A screenshot (Folio.Snap or Playwright) taken at `complete` could show a half-loaded image.

## Decision

After patching a render, `LivePreview` collects the images under the preview root that are still loading
(`src` set, `complete` false) and keeps the preview pending until each fired `load` or `error`
(`render/imageSettle.ts`). A failed image counts as settled (the browser shows the broken-image state). One stuck
request is bounded by a 10 s timeout so the page cannot stay pending for ever. Images are not blocks: they add
nothing to `blockErrors`. Vitest: `tests/unit/render/imageSettle.test.ts` (settling, timeout, and `render.completed`
held back until the image settled; the last test fails without the change).

Not covered: an image whose element is kept across a later patch is not checked again (it is already complete or
was checked when it was created).

## Consequences

A document with a very slow image keeps the page pending for up to 10 s (Folio.Snap's render timeout is 60 s).
