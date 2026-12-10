# 0231. The `style` attribute in the preview: property and function allowlists, and paint containment

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.5

## Context

SPEC 4.1 keeps `style` in raw HTML (coloured spans are common in agent output). A free `style` can
load remote resources (`url()`, `image-set()`), and can lay document content over the app's own UI,
for example a fake "Load remote content" bar or a full-pane overlay that captures clicks.

## Decision

- **`styleFilter.ts`** (worker and page): an allowlist of properties (text, colour, box, border, table,
  flex and grid layout). Not allowed: `position`, insets, `z-index`, `transform`/`translate`, `filter`,
  `mask`, `clip-path`, `box-shadow`, `outline`, `animation`, `transition`, `content`, `cursor`, custom
  properties and anything unknown. An allowlist of functions (colours, `calc`/`min`/`max`/`clamp`,
  gradients); `url()`, `image-set()`, `var()`, `attr()`, `expression()` and the rest are refused by
  omission, in any letter case. A declaration containing a backslash, comment, `@`, braces, `<`, `>` or a
  control character is refused whole, so no CSS tokenizer trick has to be understood. Function-like text
  inside quotes is also refused (conservative). Refused declarations are dropped; the rest are rebuilt.
- **Containment (`preview.css`):** the preview pane has `contain: paint`; the document's content
  (`.folio-markdown`) has `position: relative; z-index: 0; isolation: isolate`, so whatever an allowed
  property does (a negative margin, a text shadow) stays inside the pane and below the app's own
  elements. The remote-content bar is `position: sticky; z-index: 2` outside the content element.
- Classes are allowlisted to the ones Folio's own Markdown output uses, so a document cannot borrow the
  bar's class (`folio-remote-bar`) or any other app class.

## Consequences

- Most hand-written inline styles still work; layout tricks with `position` do not.
- Playwright checks that a full-pane `position:fixed; z-index:9999` overlay and a fake
  `class="folio-remote-bar"` neither cover nor imitate the real bar (`content.spec.ts`).
- Revisit if users need a property that is refused today; each addition needs a reason that it cannot
  load anything or escape the pane.
