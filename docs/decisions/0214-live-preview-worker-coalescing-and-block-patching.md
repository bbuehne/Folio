# 0214. Live preview: render worker, coalesced renders and keyed block patching

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.14

## Context

SPEC 5.2 asks for a live preview that updates while typing, under 150 ms for typical documents,
without rebuilding the page on each keystroke and without losing the reader's place. ADR 0213 put
`parse` + `toHast` in a dedicated Web Worker. The worker cannot hand DOM nodes to the page, and the
page must never insert untrusted HTML strings (folio-7aq.5 has not landed yet, see ADR 0216).

## Decision

**Pipeline.** `src/render/renderWorker.ts` (Vite `?worker`, created lazily by `workerBackend.ts`,
restarted after a worker error) runs `MarkdownRenderer`: `parse`, `toHast` with raw HTML dropped and
the preview URL policy as a hast transform (ADR 0216), then `toBlocks`. Each top-level hast child is
one block: a structured-clone friendly "light" tree (tag, attribute pairs mapped from hast properties
with `property-information`, text). The page builds DOM from it with `createElement`,
`setAttribute` and `createTextNode` only (`patch.ts`).

**Block keys.** Each block's key is a 106-bit fingerprint (cyrb53 with two seeds) of its light tree
with the `data-source-*` positions taken relative to the block's own start (the first positioned
element in pre-order, so a footnotes section is keyed by its content, not its absolute place).
Equal keys render identically up to a uniform shift of positions.

**Sending less.** The worker remembers the keys of its last four results. A request names the
result the page currently shows (`baseId`); blocks whose key that result had are sent without
their tree. On a one-character edit in long-document.md (2,953 blocks) one tree crosses the
worker boundary instead of 2,953. If the page lacks a key it was promised (`MissingBlockError`), it
re-renders without a base.

**Patching.** `patchBlocks` keeps the matching prefix and suffix, then resolves every middle block
(reuse a pooled node with that key, clone a node already on the page, or build a new one) before
touching the DOM, removes unused nodes, inserts in order moving a node only when it is out of
place, and re-numbers `data-source-*` on kept blocks by the line and offset delta. The preview is
never rebuilt as a whole on a keystroke; untouched blocks keep their identity (asserted in
Playwright: after an edit in kitchen-sink.md every top-level node but the edited one is the same
object).

**Scheduling (debounce by coalescing).** At most one render is in flight. Edits made in the same
task are batched (a zero-delay timer); edits made while a render runs are folded into one follow-up
render of the newest text when it returns. An intermediate result is applied (it is newer than what
the pane shows) but does not complete the render state (ADR 0215). Results for a document that is no
longer open are dropped. A fixed trailing delay was tried first (25 ms trailing, 100 ms max wait):
measured, it only added 25 ms to every keystroke, because coalescing already prevents queued stale
work, so it was removed (`DEBOUNCE_MS = 0`).

**Build note.** Vite resolves packages with the `browser` export condition, which maps
`decode-named-character-reference` (micromark's `&name;` decoder) to a DOM implementation that
fails in a worker (`document is not defined`). `vite.config.ts` gives worker bundles that package's
DOM-free default entry (`workerSafeEntityDecoder`). The worker bundle is checked by the Playwright
suite (the preview renders).

## Measurements

Playwright, Edge (msedge channel), against `dist/`, Split mode, dev machine, one Playwright worker,
2026-12-10. Latency is keydown (capture phase, before Monaco) to the preview DOM showing that
version (`data-folio-preview-version`, set right after the patch) and to the next animation frame.
Keystrokes paced so each renders on its own.

| Fixture | Keys | keydown to DOM patched | keydown to next frame |
|---|---|---|---|
| kitchen-sink.md (4.3 KB) | 25 | p50 18.4, p90 23.8, max 28.6 ms | p50 30.4, p90 34.1, max 36.1 ms |
| long-document.md (152 KB, 4,025 lines) | 15 | p50 131.4, p90 140.4, max 150.2 ms | p50 132.7, p90 142.1, max 151.8 ms |

A burst of 12 keys typed with no delay into long-document.md settled 158 ms after the first key
(last key to DOM 138.5 ms). Worker breakdown for long-document.md per edit: parse 66-102 ms, toHast
8-15 ms, blocks 7-11 ms, round trip 84-127 ms. With the 25 ms trailing delay the same runs gave
kitchen-sink p50 33.4 ms and long-document p50 160 ms. Under the full parallel e2e suite (several
browsers at once) long-document reached p90 237 ms.

The typical-document target (150 ms) is met by a wide margin and is asserted (median under 150 ms)
in `tests/e2e/preview.spec.ts`. long-document.md is measured, not gated: it is at the target
because full re-parsing dominates. Incremental parsing is out of scope; revisit if real documents
of that size are common.

## Consequences

- The Markdown module stays pure (no DOM, Monaco or bridge); the light tree and keys live in
  `src/render`, not in `src/markdown`.
- Renderers that produce DOM asynchronously (KaTeX, Mermaid, Vega, Shiki, Leaflet) will hang off
  blocks; a block's key changes when its source does, so their output can be cached per key.
- Not measured inside WebView2 under Folio.exe; the Folio.App.Wpf test only checks that a real page
  renders and completes.
