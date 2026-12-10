# render

The live preview (folio-7aq.14; ADR 0214 to 0217). Turns hast from `src/markdown` into DOM in the
preview pane, patches it incrementally, keeps its scroll position and syncs it with the editor.

| File | Role |
|---|---|
| `renderer.ts` | `MarkdownRenderer`: `parse` + `toHast` (raw HTML dropped, interim URL policy) + `toBlocks`, remembering recent block keys so unchanged blocks are sent without their tree. DOM-free. |
| `renderWorker.ts`, `workerBackend.ts` | The dedicated render worker (Vite `?worker`, ADR 0213) and the page side that talks to it. |
| `blocks.ts` | hast to keyed, structured-clone friendly blocks (tag, attributes, text). DOM-free. |
| `urlPolicy.ts` | Interim link and image policy until folio-7aq.5 (ADR 0216): no remote or relative image loads, only http/https/mailto and relative links. |
| `patch.ts` | Builds DOM with `createElement` / `setAttribute` / `createTextNode` (never `innerHTML`) and patches keyed blocks. |
| `scrollMap.ts`, `scrollSync.ts` | Source line to preview position mapping and bidirectional scroll sync with loop suppression (ADR 0217). Pure. |
| `preview.ts`, `preview.css` | `LivePreview`, the controller wired in `main.ts`: scheduling, stale-result dropping, `render.completed`, notices, the size threshold, scroll preservation, link clicks. For CSV/TSV documents it renders through the table backend of `../csv/` instead (ADR 0252). |

Not built yet: DOMPurify sanitization and remote content (folio-7aq.5), and the async blocks
(KaTeX, Mermaid, Vega, Shiki, Leaflet), which hang off blocks in their own tasks.
