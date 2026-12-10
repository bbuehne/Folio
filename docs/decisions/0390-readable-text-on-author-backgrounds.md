# 0390. Raw HTML with an author background and no colour gets a contrasting text colour

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-cdg (discovered from folio-7aq.5)

## Context

`fixtures/markdown/raw-html.md` has `<div style="background:#eef;padding:8px">`. The preview inherits the theme's text
colour, which is light (`#d4d4d4`) in the dark theme: about 1.2:1 on `#eef`, unreadable. The author chose a fixed
background, so the text colour on it cannot depend on the theme either. CSS cannot select "has a background but no
colour", and `contrast-color()` is not available in every WebView2 build we support.

## Decision

The style filter (`styleFilter.ts`, ADR 0231) already rebuilds every `style` value, in the worker and again on the page.
It now also appends `color: <c>` when the kept declarations set `background`, `background-color` or `background-image`
to a colour Folio can read and set no `color`. `<c>` is `#1f2328` or `#ffffff`, whichever has the higher WCAG contrast
with the background (`styleContrast.ts`). Readable colours: hex, `rgb()`, `hsl()`, CSS named colours, alone or as
gradient stops (stops are averaged by luminance). Not touched: a style with its own `color` (any value, even a poor
one: the author's choice stands), `transparent`, colours with alpha under 0.5 (the theme shows through), and values
using `color-mix()`, `oklch()`, `lab()`, `lch()`, `oklab()`, `hwb()` or `color()`, which Folio does not evaluate.
The filter is idempotent (the second pass sees the colour). Sanitization is not weakened: nothing is allowed that was
refused before; one safe declaration is added.

## Consequences

- The `style` of an element changes from what the author wrote (a `color` is added). Tests that compared the exact
  style string were updated (`styleFilter.node.test.ts`, `xss.node.test.ts`).
- Children without their own background inherit the added colour; a link inside such a block still uses the theme's link
  colour and can be poor on a light background (not handled).
- An element with a class-driven or inherited background (no inline style) is outside this filter's reach.
- Revisit: replace the JS luminance by `contrast-color()` once WebView2 ships it everywhere; support more colour spaces.
