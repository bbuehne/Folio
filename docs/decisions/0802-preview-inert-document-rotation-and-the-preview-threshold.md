# 0802. Preview blocks are built in a fresh inert document every 64 blocks; the preview threshold stays 5 MiB

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** folio-8gx.1 (M8 performance pass)

## Context

The M8 measurements (docs/PERFORMANCE.md) found the rendered view of Markdown far slower than the worker's parse:
in Release Folio a 1 MiB file took 2.9 s from open to render, a 5 MB file 59.5 s, while the worker needs about
1.5 s per MiB (Node measurement of `MarkdownRenderer.renderAsync`: 1 MiB 1.46 s, 2 MiB 3.2 s). In Edge with the
fake host the first render of 2 MiB took 23.8 s. A CPU profile of that render showed 6.2 s of 10 s self time in
`Document.adoptNode`, called from `buildNode` in `src/render/patch.ts`.

`buildNode` builds each new block in one inert document (`createHTMLDocument`, no browsing context, ADR 0230), runs
DOMPurify on it in place and adopts the result into the page. DOMPurify creates a `NodeIterator` on the inert document for
every sanitize. Chromium keeps every `NodeIterator` registered on its document until a garbage collection, and each node
removed from that document (adoption removes it) is reported to all of them. With one inert document for the page's
lifetime, block N walks about N iterators: a first render of N blocks is O(N^2). 2 MiB of generated Markdown is about
15,000 blocks.

The default `largeFile.previewThresholdBytes` (5 MiB, ADR 0215) was to be "set by measurement in M8" (ARCHITECTURE 4.5).

## Decision

1. **Rotation.** `inertDocument` makes a new inert document after `INERT_DOCUMENT_BLOCKS` (64) builds. The walk per
   adoption is then bounded by the iterators of at most 64 sanitize calls. Nothing else changes: same allowlist, same
   DOMPurify pass, same adoption. A unit test (`patch.test.ts`, "inert document rotation") asserts that 3 x 64 + 1 builds
   used at least three inert documents; `tests/perf/preview.spec.ts` (not part of `ci`) fails if a 2 MiB first render
   takes 15 s or more (measured 2.9 s).
2. **Threshold stays 5 MiB.** After the fix, in Edge: rendered open 256 KiB 0.55 s, 1 MiB 1.4 s, 2 MiB 2.9 s, 4.9 MB 7.4 s;
   split-view keystroke to updated preview 100 KiB 82 ms, 1 MiB 0.68 s, 2 MiB 1.5 s. Lowering the threshold to 2 MiB was
   tried and reverted: the same setting gates CSV/TSV, whose preview shows the first 2,000 rows and opened a 5 MB file
   in 0.99 s, so a lower value would take the table away from common data files to spare a rare multi-megabyte Markdown
   file a wait. A 2 to 5 MiB Markdown document now renders in 3 to 8 s without freezing Folio's window (the WPF UI thread
   stayed under 45 ms per message in every measurement).

## Consequences

- First renders are linear in blocks again; the patch's main-thread work is still one task: the longest page task was
  0.73 s at 1 MiB and 3.4 s at 4.9 MB (the Markdown page's own scrolling and the hidden editor wait during that task, Folio's
  window does not). Time-slicing the first patch is follow-up work (folio-8gx.8).
- Live updates of documents above about 1 MiB lag by the worker's full parse (about 0.7 s per MiB). SPEC 5.2's 150 ms
  target is for typical documents and still holds (82 ms at 100 KiB).
- If DOMPurify stops creating iterators, or Chromium stops keeping them, the rotation costs one `createHTMLDocument` per 64
  blocks, which is negligible.
