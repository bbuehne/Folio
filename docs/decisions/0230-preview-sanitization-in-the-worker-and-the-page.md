# 0230. Preview sanitization runs in the render worker and again in the page (DOMPurify)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.5 (supersedes the interim policy of ADR 0216)

## Context

SPEC 4.1 allows raw HTML in Markdown, sanitized with DOMPurify. The preview lives in the app page,
which holds the bridge, so anything that runs there can drive the host. Documents come from AI
agents and from anywhere else, so the preview's input is hostile by assumption. The preview already
builds DOM from a light tree made in a Web Worker (ADR 0213, 0214) and patches blocks by key.

Options for where sanitization runs:

1. Only on the page, with DOMPurify on an HTML string. Needs `innerHTML`-style parsing in the page and
   throws away the worker's light tree.
2. Only in the worker (DOMPurify needs a DOM; the worker has none), so a hast sanitizer.
3. Both: a hast sanitizer in the worker, and DOMPurify on the page on the DOM the page builds, with
   `patch.ts` checks as a third layer.

## Decision

Option 3.

- **Worker (`src/render/sanitize.ts`):** `toHast(rawHtml: 'keep')`, then `hast-util-raw` (re-parse the
  raw HTML through parse5, as rehype-raw does, so nesting matches the browser and entities are decoded),
  then `hast-util-sanitize` with `FOLIO_SCHEMA` (GitHub's schema narrowed to `allowlist.ts`; script,
  style, template, iframe, object, embed, svg, math, form controls, media, meta, link, base are dropped
  *with their content*), then `addSourcePositions` (after the sanitizer, so every `data-source-*` is
  Folio's), then the `user-content-` prefix for `id`, `name` and ARIA id references (idempotent), the
  class allowlist, the style filter (ADR 0231) and the URL policy (ADR 0232-0234).
- **Page (`patch.ts` + `purify.ts`):** each new block is built in an inert document with the same
  allowlist and `checkedAttributeValue`, then DOMPurify 3.5.1 runs on it `IN_PLACE` with Folio's tag and
  attribute lists and hooks for `style`, `href` and `src`, then the node is adopted into the page. If
  DOMPurify reports the environment unsupported, nothing is shown.
- **Behind both:** the page CSP (`script-src 'self'`, `connect-src 'self'`, `frame-src 'none'`,
  `form-action 'none'`, `base-uri 'none'`, `object-src 'none'`, `media-src 'none'`) and the host's
  request filter and navigation guard (ADR 0233, 0234, 0090).

Removed in every layer: scripts, `on*` handlers, `javascript:`/`vbscript:`/`data:text/html` and every
other non-allowlisted URL scheme, forms and form controls, iframes and frames, `<base>`,
`<meta http-equiv>`, SVG (so SVG script and `foreignObject`) and MathML, `srcset`, `srcdoc`,
`formaction`, `ping`, `target`, `rel`. `id`/`name` must carry `user-content-` so a document cannot
clobber app ids or globals.

## Consequences

- The worker does the expensive parse; the page's DOMPurify pass is per new block only (patching keeps
  untouched blocks), so the latency budget of ADR 0214 holds (Playwright latency tests still pass).
- New dependencies, pinned exactly: `dompurify` 3.5.1 (MPL-2.0 OR Apache-2.0), `hast-util-raw` 9.2.2,
  `hast-util-sanitize` 5.0.2, `vfile` 6.0.3 (MIT), recorded in `THIRD_PARTY_NOTICES.md`.
- DOMPurify `IN_PLACE` does not work under happy-dom 21 ("root node is forbidden"), so the page-side
  tests run under jsdom 31.0.1 (dev dependency, MIT) with `// @vitest-environment jsdom`.
- Tests: an XSS corpus of about 90 cases (`tests/unit/render/xssCorpus.ts`) checked in the worker
  (node), through the full page pipeline (jsdom + DOMPurify), and in real Edge with every element
  hovered, focused and clicked (`tests/e2e/sanitize.spec.ts`: nothing runs, no navigation, frame,
  popup or request outside the document folder).
- Revisit if DOMPurify gains a worker-capable mode (one sanitizer instead of two).
