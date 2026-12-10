# 0302. Charts: the vega scope allowlist and per-chart ids

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.8

## Decision

`render/vegaPolicy.ts` (DOM-free) is the `vega` kind of `blockPolicy.ts`. Tags: `svg g defs clipPath rect
path line circle text tspan linearGradient radialGradient stop`, plus the root `div` and `pre`. Attributes
have strict grammars: colours, `url(#id)` only, transforms, path data up to 2,000,000 characters (full
precision numbers), fonts, class tokens (`mark-*`, `role-*`, `background`, `foreground`, `marks`, `root`,
`folio-vega*`), `aria-*`, `role` in `graphics-*`. No `style`, `on*`, `href`, `image`, `a` or
`foreignObject`. The policy is enforced by the worker's `sanitizeScopedTree`, `patch.ts` `buildScoped` and a
scoped DOMPurify pass (`purify.ts`).

Ids (clip paths, gradients) are prefixed `fvN-` per chart so several charts never collide, and `url(#...)`
references are rewritten. `xssChecks.ts` allows exactly that shape for kind `vega`.

Tests: every element Vega draws survives for real specs (bar, line, scatter, layered, Vega with a link,
tooltip and remote image, plus arc, area, heat map, histogram, facet, text, rules and geoshape); only
namespaces, links, images and event hints are dropped; 15 hostile chart specs are in the XSS corpus.
