# 0291. The mermaid scope: Folio rebuilds Mermaid's SVG, with a constrained `<style>`

- **Status:** Accepted (revisit)
- **Amended by:** ADR 0883 (Mermaid 13)
- **Date:** 2026-12-10
- **Task:** folio-7aq.7

## Context

ADR 0230 says nothing reaches the preview unsanitized; ADR 0260 gives each async-block kind its own scope
allowlist. Mermaid's SVG needs much more than KaTeX's: about 30 SVG element types, ids and `url(#id)`
references between them (markers, gradients, clip paths, filters), inline styles with junk in them (`undefined;`),
a `<style>` element with the diagram's whole stylesheet (`#id .node rect{...}`), and `a` elements for links. Ids
must not clobber page ids (ADR 0230's `user-content-` rule), and several diagrams share a page.

## Decision

`mermaidPolicy.ts` (DOM-free) is the scope allowlist; `mermaidSvg.ts` applies it; the scoped DOMPurify pass checks
again. Recorded output of Mermaid 12.4.1 for 22 diagram types (`scripts/record-mermaid.ts`, Edge) is the test
corpus (`tests/unit/render/mermaid-recorded/`).

- **Parsing:** the SVG string is parsed by `DOMParser` as HTML (an inert document: no script runs, nothing loads)
  and must be exactly one `svg` element in the SVG namespace with the id Folio gave the render; anything else
  (text around it, HTML breaking out of foreign content) is refused as an error.
- **Rebuilding:** a new tree is built element by element with `createElementNS` in an inert document. Elements:
  `svg g path rect circle ellipse line polyline polygon text tspan title desc defs marker style linearGradient
  radialGradient stop clipPath filter feDropShadow feGaussianBlur feOffset feFlood feComposite feMerge feMergeNode
  feBlend feColorMatrix switch a symbol`, SVG namespace only. Not allowed, with their content: `foreignObject`,
  `script`, `image`, `use`, `feImage`, `animate`, `set`, `animateTransform`, every HTML element inside the SVG.
  (`symbol` holds Mermaid's sequence and C4 icons; with no `use` allowed it never renders by reference.)
- **Attributes:** each name has a grammar (lengths, numbers, path data, transforms, colours, keywords, font stacks
  without functions or escapes); `on*`, namespaced attributes and anything unknown are dropped. `class` tokens
  starting with `folio-` are dropped (app classes cannot be borrowed).
- **Ids:** every id becomes an id of this diagram: Mermaid's own `<diagram id>-...` / `_...` ids stay, any other
  (`actor3`, `node-1`) becomes `<diagram id>--<id>`; ids that do not match `[\p{L}\p{N}_.:-]{1,200}` are dropped.
  References (`url(#...)` in attributes, styles and the stylesheet; `aria-labelledby`, `aria-describedby`) follow
  the mapping. A `url()` may only reference an id of the same diagram; `url(https:...)` and every other function
  except `rgb()`/`hsl()` colours and `drop-shadow`/`brightness`/`blur` filters is dropped.
- **Links:** `a` keeps `href` (from `href` or `xlink:href`) only if the preview's link policy (`isSafeHref`)
  accepts it; clicking it goes to the host as `link.open` like any preview link (ADR 0232); the page never
  navigates. Mermaid's `strict` mode already drops `javascript:` links and click callbacks.
- **The `<style>` element:** allowed only in this scope, and its text is rebuilt rule by rule
  (`sanitizeMermaidCss`): every selector must start with `#<this diagram id>` followed only by descendant or child
  steps, classes, ids, type names, `*`, `[data-look|id|class ...]` tests and `:hover :root :first-child
  :last-child ::before ::after` (no `+` or `~`, which could reach page elements after the diagram; no `:has`);
  every declaration goes through the attribute value grammars; at-rules (`@import`, `@font-face`, `@keyframes`,
  `@media`) and nested blocks are dropped; a comment, backslash or `<` empties the whole sheet. So a diagram's
  stylesheet can only restyle its own diagram, with values that load nothing. Mermaid's edge animations
  (`@keyframes`) are therefore not shown.
- **Second layer:** the scoped DOMPurify instance (`purifyScopeContent`) gets the same tag list and the same
  attribute function (with no diagram id: any `user-content-mermaid-*` id or reference), keeps DOMPurify's own URI
  check on `href`, and filters `<style>` text through the same CSS rebuild (`scopedStyleText`); in any other
  scope a `<style>` is removed. On every recorded diagram the DOMPurify pass changes nothing (a test), so the two
  layers agree.
- **Painting:** the diagram's wrapper has `contain: paint` and `overflow-x: auto`; no `position` or `z-index`
  value survives, so a diagram cannot draw over the page.
- **Duplicates:** a cached result is cloned into each block that shows it, so two identical diagrams on a page
  share ids. Accepted: references resolve to identical definitions; nothing else depends on uniqueness.

## Consequences

- Diagram types whose output uses something outside the list lose that part (tested: every recorded type keeps
  every element but `foreignObject`). Journey diagrams lose their `foreignObject` icons.
- Updating Mermaid means re-running `node scripts/record-mermaid.ts` and the policy tests.
