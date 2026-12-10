# 0290. Mermaid runs on the page, loaded lazily, one diagram at a time

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.7

## Context

SPEC 4.1 asks for Mermaid diagrams in the preview. The async-block seam (ADR 0260) lets a kind render in the
render worker or on the page. Mermaid 12.4.1 lays text out with the DOM (`getBBox`, `getComputedTextLength`,
measurement elements appended to the document), so it cannot run in a worker without a DOM. It also keeps global
state: `mermaid.initialize` sets one site configuration for every later render, and diagram databases are module
singletons. Its bundle is large (3.6 MB over 77 chunks, measured below) and most documents have no diagram.

## Decision

- **Worker:** a ```` ```mermaid ```` fence (exactly `language-mermaid`, case-sensitive like GitHub) becomes the
  scope root `div.folio-mermaid[data-folio-block=mermaid] > pre.folio-mermaid-source > code` holding the source as
  text (`mermaidPlaceholder`, checked by `sanitizeScopedTree`). Nothing is rendered there.
- **Page:** `MermaidBlocks` (`src/render/mermaid.ts`) is the kind's page renderer. It loads Mermaid with
  `import('mermaid')` on the first diagram, so a document without one never fetches Mermaid's chunks (tested in
  Playwright). It renders into an off-screen, `aria-hidden`, `visibility: hidden` work element appended to `body`
  (laid out, so text can be measured; never inside the preview), at the block's width in 50 px steps (gantt fills
  its container). The SVG string then goes through ADR 0291 and is adopted next to the source, which CSS hides.
- **One at a time:** every render goes through a promise queue and calls `initialize` with that render's
  configuration first, so renders never interleave on Mermaid's global state. Several diagrams per page work
  (12 in `mermaid.md`, each with its own id `user-content-mermaid-<n>`, a page-wide counter).
- **Cache:** an LRU (100) of the *promise* per palette key + width + source, so a duplicate diagram on a page, a
  block rebuilt by an edit nearby, or a theme switch back costs one render. Syntax errors are cached too; a failed
  chunk load is not (the next diagram retries).
- **Errors and timeouts:** a syntax error (`suppressErrorRendering: true`, so Mermaid throws instead of drawing its
  bomb diagram) rejects the mount; `AsyncBlockHost` shows the inline error box ("Mermaid error" plus Mermaid's
  message, text only) and counts it in `blockErrors`. The seam's 10 s timeout applies; a result arriving after the
  timeout, after the content was cleared, or after a newer mount of the block is dropped. A copy of a page error
  box that `patch.ts` cloned for a duplicate block is counted too (`data-folio-page-error`, set by
  `showBlockError`).
- **Limits:** sources over 50,000 characters are refused before Mermaid; Mermaid's `maxTextSize` (same) and
  `maxEdges` (500) are fixed; the SVG string is refused over 8 MB or 100,000 elements or depth 256 (ADR 0291).

## Measurements (2026-12-10, this machine, Edge via Playwright, built page)

- Bundle: no Mermaid code is in the editor entry (3,688,625 bytes after this change); it gains only Folio's own Mermaid modules (policy, config, SVG builder, renderer:
  66 KB of TypeScript and CSS source before minification; the entry size before this change was not measured). Mermaid's lazy closure is 77 chunks, 3,608,721 bytes; the first `import('mermaid')` loads
  `mermaid.core` (639,420 bytes) and then each diagram type's chunks on use (flowchart: dagre and its graph library;
  the Langium parser chunk, 644 KB, only for the diagram types that use it; cytoscape 441 KB only for mindmap and
  architecture).
- First render of `fixtures/markdown/mermaid.md` (12 diagrams of 12 types), `doc.open` to render-complete: about
  600 to 750 ms cold (chunk loads included), about 60 to 80 ms with Mermaid loaded and a cold cache (an edit to one
  diagram re-renders one), about 30 to 45 ms fully cached. Printed by `tests/e2e/mermaid.spec.ts` as `[mermaid]`.

## Residual risk

Mermaid's draw step runs in the live document before Folio's sanitizer sees anything: it builds its SVG in the
off-screen element with d3. What can happen there is bounded by: `securityLevel: 'strict'` (Mermaid sanitizes
labels with DOMPurify and drops click handlers), `htmlLabels: false` (no HTML in labels, ADR 0294), every
`%%{...}%%` directive and front matter `config` removed before Mermaid sees the text (ADR 0292), the page CSP
(`script-src 'self'`, no inline script, no `eval`), and the WebView2 request filter (nothing outside the app host
loads). The output reaching the preview is rebuilt by Folio (ADR 0291) whatever Mermaid produced.

## Consequences

- Rendering a diagram costs main-thread time (tens of ms each, once per source thanks to the cache).
- Revisit if Mermaid offers a DOM-free (worker) renderer, or if a sandboxed iframe for drawing becomes worth its
  complexity.
