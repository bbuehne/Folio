# 0260. Async blocks: rendered in the worker, sanitized by per-kind scope allowlists, settled on the page

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.6, folio-7aq.10 (the seam Mermaid folio-7aq.7, Vega .8, maps .9 and render-complete .18 build on)

## Context

SPEC 4.1 asks for KaTeX math, Shiki code highlighting, Mermaid, Vega-Lite and Leaflet maps in the
preview, each failing as an inline error box, never a blank or crashed preview. The preview's rule
(ADR 0230) is that nothing reaches the page unsanitized: a hast sanitizer in the worker, then the page
builds each block in an inert document and runs DOMPurify on it. KaTeX and Shiki output does not fit
that general allowlist: KaTeX needs about 230 classes, many inline `style` lengths, `position:
relative`, and SVG (`svg`, `path`, `line`); Shiki needs one colour per token per theme. Widening the
general allowlist would hand the same markup to every raw HTML snippet in a document.

Questions: where renderers run (worker or page), how their output is represented and sanitized, how
results are cached, and how the page knows when everything has settled.

## Decision

**Representation.** A rendered block is an ordinary element of the light tree whose root carries
`data-folio-block="<kind>"` (`math`, `code`; later `mermaid`, `vega`, `map`). The subtree under it is a
*scope*: it is checked against that kind's allowlist only (`src/render/blockPolicy.ts`, DOM-free,
shared by worker and page). Nothing else changes in the block protocol: keys, reuse and patching work
as before (ADR 0214).

**Where rendered.** KaTeX and Shiki are pure string/token producers and run in the render worker
(`asyncBlocks.ts`), off the main thread, so typing never waits on them. KaTeX and each Shiki grammar are
loaded on first use (dynamic `import`, own chunks). `MarkdownRenderer.renderAsync` awaits what a
document needs before rendering; `render` (sync) renders with whatever is loaded (a formula whose
renderer is not loaded stays as its source in `code`). Renderers that need a DOM (Mermaid, Vega,
Leaflet) will run on the page through `AsyncBlockHost` (`asyncBlockHost.ts`): the worker leaves a scope
root holding the source, the page renderer of that kind mounts into it.

**Sanitization, three layers, no unsanitized insertion:**

1. Worker: placeholders are found on the already sanitized tree (ADR 0230), so a document cannot plant
   them with attributes of its own: `data-*` other than Folio's are stripped by the general sanitizer,
   so a document cannot write `data-folio-block` either (tested: "forged math scope", "raw pre code
   shaped like a code block" in the XSS corpus). Renderer output is parsed into hast
   (`hast-util-from-html` for KaTeX; Shiki tokens are turned into hast directly) and rebuilt through
   `sanitizeScopedTree(kind)`: element names, attribute names and attribute values are each checked;
   anything refused is dropped with its content; a refused root fails the block.
2. Page build (`patch.ts`): a light element that opens a scope is built with the same scope allowlist
   (`scopedAttributeValue`), SVG tags in the SVG namespace, in the inert document.
3. Page DOMPurify (`purify.ts`): scopes are detached into empty slots, the general pass runs on the rest
   unchanged, then each scope gets its own DOMPurify instance with only that kind's tags and attribute
   names (`ALLOW_DATA_ATTR: false`, `KEEP_CONTENT: false`), and a hook that applies
   `scopedAttributeValue` (the scope root is the only element allowed `data-folio-block` and the root
   attributes). An unknown kind is removed. The general pass never sees scope markup, and scope rules
   never apply outside a scope.

The scope allowlists hold no URL attribute, no handler, no `id`/`name`, no `foreignObject`/`use`/
`animate`/`a`/`img`/`script`; `style` in the math scope allows only listed properties with bounded
lengths, colours as hex or names and `position: relative`; in the code scope only `--sl`, `--sd`, `--sh`
with hex colours. Classes are allowlisted per kind (KaTeX: the classes of the installed `katex.css` plus
Folio's; a unit test fails if a KaTeX upgrade adds one).

**Caching.** By content in the worker: math by display mode + TeX (LRU 2,000), code by grammar +
language + text (LRU 500). A cached code rendering is also pre-serialized for the block fingerprint
(`markStable`), so a 1,100-line highlighted block costs nothing on later edits elsewhere. Because block
keys are content fingerprints, unchanged math and code blocks are reused on the page without rebuilding.

**Settling.** After each patch `LivePreview` calls `AsyncBlockHost.run(content)`. For every new scope
element the page renderer of its kind runs; each block's state is on the element as
`data-folio-block-state` (`pending`, `done`, `error`). A renderer that throws, rejects or exceeds 10 s
turns its block into an inline error box (text only) and counts as an error. `run` is synchronous when
nothing waits (documents without async work complete exactly as before) and otherwise a promise;
`LivePreview` stays `pending` and holds `render.completed` back until it settles, then reports
`blockErrors` = worker errors (bad formulas) + page errors. A newer render supersedes a settling one.
`AsyncBlockHost.pending` and `whenSettled()` expose the same state to folio-7aq.18. Today's page
renderers: math waits for `document.fonts` (KaTeX fonts, so render-complete and Folio.Snap never see
fallback glyphs); code adds the toolbar (ADR 0266).
*(2026-12-22, folio-927.8: the 10 s count a block's own work, not its wait behind other blocks, and a run waits for all blocks
still pending, see [ADR 0864](0864-a-blocks-time-limit-counts-its-own-work.md).)*

## Consequences

- Each future block kind adds a scope kind to `blockPolicy.ts` with its own allowlist and tests, and a
  page renderer if it needs the DOM; the general allowlist does not grow.
- Raw `<pre><code>` in a document is treated like a fence (highlighted); that is the same output a fence
  gives and is sanitized the same way.
- The XSS corpus now runs through `renderAsync` in node and jsdom and in Edge, with math and code cases.
- Revisit: if a renderer ever needs attributes that cannot be value-checked (URLs in Mermaid links,
  for example) its scope must route them through the URL policy, not a wider allowlist.
