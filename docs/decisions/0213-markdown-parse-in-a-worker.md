# 0213. Markdown parsing runs in a dedicated Web Worker for the live preview

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Supersedes:** 0032

## Context

ADR 0032 left main thread vs worker to folio-7aq.4's measurement against the SPEC 5.2 target
(live preview under 150 ms while typing). Measured on 2026-12-10 with the finished module
(Node 24.18 under Vitest on the dev machine; not yet inside WebView2), six runs each:

| Fixture | Size | parse | toHast | hastToHtml |
|---|---|---|---|---|
| kitchen-sink.md | 4.3 KB, 215 lines | 10-13 ms warm (37 ms first run) | 1-5 ms | ~1 ms |
| long-document.md | 152 KB, 4,025 lines | 216-361 ms | 20-50 ms (one 199 ms outlier) | 16-26 ms (one 273 ms outlier) |

Typical documents fit the budget on the main thread; a long one does not, and a 300 ms parse on
the main thread would also stall Monaco typing. The module is pure and DOM-free (ADR 0030).

## Decision

- The module API stays synchronous and pure.
- The live preview (folio-7aq.14) calls `parse` + `toHast` in a dedicated Web Worker (Vite
  `?worker`, as Monaco's workers) for every document, not only large ones, so there is one code
  path. The worker posts back hast (or the HTML string); sanitization and DOM work stay on the
  page (ADR 0212). Stale results are dropped by render `seq` (ARCHITECTURE 10.1).
- Incremental parsing is not attempted now. If the WebView2 numbers for large files are still
  too slow, folio-7aq.14 debounces large documents and records that in its own ADR.

## Consequences

- folio-7aq.14 owns the worker wiring and re-measures inside WebView2.
- Anything added to the module must stay structured-clone friendly in its outputs (hast, front
  matter data, headings without the mdast `node` if posted across).

## Alternatives considered

- **Main thread below a size threshold, worker above:** two paths to test for a gain of a few
  milliseconds of message passing.
- **Main thread always:** fails the budget on the long fixture.

## References

- SPEC 5.2, 5.10; ARCHITECTURE 3.1, 7, 10.1, section 11 item 20; ADR 0030, 0032, 0212
- Beads: folio-7aq.4, folio-7aq.14
- Monaco ESM integration (Vite workers): https://github.com/microsoft/monaco-editor/blob/main/docs/integrate-esm.md
