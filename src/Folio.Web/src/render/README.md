# render

The live preview (folio-7aq.14, folio-7aq.5, folio-7aq.6, folio-7aq.10; ADR 0214 to 0217, 0230 to 0235, 0260 to 0266). Turns hast from
`src/markdown` into sanitized DOM in the preview pane, patches it incrementally, keeps its scroll
position and syncs it with the editor.

| File | Role |
|---|---|
| `renderer.ts` | `MarkdownRenderer`: `parse` + `toHast` (raw HTML kept) + the sanitizer stage + `toBlocks`, remembering recent block keys so unchanged blocks are sent without their tree. DOM-free. |
| `sanitize.ts` | The worker's sanitizer (ADR 0230): `hast-util-raw`, `hast-util-sanitize` with `FOLIO_SCHEMA`, then `addSourcePositions`, the `user-content-` prefix, class and style filters and the URL policy. DOM-free. |
| `allowlist.ts` | The element, attribute and class allowlists shared by the worker, `patch.ts` and DOMPurify; `checkedAttributeValue`. |
| `styleFilter.ts` | The `style` attribute policy (ADR 0231): property and function allowlists, no `url()`, no positioning. DOM-free. |
| `urlPolicy.ts` | Links and images under a `ContentPolicy` (ADR 0232 to 0234): http/https/mailto and relative links; images from `data:image/`, the document folder (`resourceBase`) or, when allowed, remote https. DOM-free. |
| `userCss.ts` | `UserCssLayer`: the user's `preview.css` as a constructable stylesheet applied after the built-in ones, replaced or removed live (ADR 0271, 0272). |
| `purify.ts` | The page's DOMPurify instance and hooks, run in place on each new block (ADR 0230). |
| `renderWorker.ts`, `workerBackend.ts` | The dedicated render worker (Vite `?worker`, ADR 0213) and the page side that talks to it, one request at a time, each with a time limit (ADR 0862). |
| `renderLimit.ts` | The time limit of a render, and the pauses before a stopped document is tried again (ADR 0862). DOM-free. |
| `renderParts.ts` | A large worker answer in parts of at most `PART_CHARS` serialized characters, one page task each, and their reassembly (folio-3h5, ADR 0807). |
| `fontWarmup.ts` | Lays out a hidden sample of the preview's text styles, each with Latin and other scripts, in parts when the page is idle, so the first render maps no font file (folio-3h5). |
| `blocks.ts` | hast to keyed, structured-clone friendly blocks (tag, attributes, text). DOM-free. |
| `patch.ts` | Builds DOM with `createElement` / `setAttribute` / `createTextNode` (never `innerHTML`) in an inert document, runs DOMPurify on it and adopts it; patches keyed blocks. Its own attribute checks stay as defence in depth. |
| `scrollMap.ts`, `scrollSync.ts` | Source line to preview position mapping and bidirectional scroll sync with loop suppression (ADR 0217). Pure. |
| `blockPolicy.ts` | Async-block scopes (ADR 0260): the per-kind tag, class, attribute and style allowlists for math and code, `sanitizeScopedTree` for the worker and `scopedAttributeValue` for the page. DOM-free. |
| `asyncBlocks.ts` | The worker stage: finds math and code placeholders in the sanitized tree, renders them (cached by content) and checks the output with the scope allowlist. DOM-free. |
| `math.ts` | KaTeX (loaded on first use) with Folio's options and the inline error box (ADR 0262). DOM-free. |
| `highlight.ts` | Shiki with the JavaScript engine, the bundled grammars and three themes as CSS variables (ADR 0264, 0265). DOM-free. |
| `asyncBlockHost.ts` | The page side: runs page renderers per new block, block state, error boxes, the limits on work and waiting, cancelling, `pending` / `whenSettled()` (ADR 0260, 0864). |
| `blockTurn.ts` | How a renderer with a queue says that a block waits or starts (`BlockClock`), and one job shared by several blocks (`SharedTurn`, ADR 0864). DOM-free. |
| `pageBlocks.ts`, `math.css`, `code.css` | The math font wait and the code toolbar (copy, line numbers; ADR 0263, 0266) and their styles; imports KaTeX's stylesheet (fonts woff2 only, `vite.config.ts`). |
| `preview.ts`, `preview.css` (the themes and the `--folio-md-*` variable contract, ADR 0270, 0274) | `LivePreview`, the controller wired in `main.ts`: scheduling, stale-result dropping, `render.completed`, notices, the size threshold, scroll preservation, link clicks (`link.open`), the content policy and the remote-content bar (`content.requestRemote`). For CSV/TSV documents it renders through the table backend of `../csv/` instead (ADR 0252). |

Tests: `tests/unit/render/` (the XSS corpus in `xssCorpus.ts`, now with math and code cases, runs in node and,
with DOMPurify, under jsdom; `asyncBlocks.node.test.ts` and `asyncBlocksPage.test.ts` cover the seam), Playwright
`tests/e2e/sanitize.spec.ts`, `content.spec.ts` and `blocks.spec.ts`.

Not built yet: Mermaid, Vega and Leaflet blocks (folio-7aq.7 to .9), which plug into the async-block seam as
page renderers with their own scope kinds.
