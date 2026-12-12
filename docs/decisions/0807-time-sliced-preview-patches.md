# 0807. Large preview patches run in time slices; a first render shows its top while the rest is built

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-8gx.8 (M8); follows ADR 0802, keeps ADR 0214's scheduling
- **Number:** 0807 because 0805 and 0806 were taken on `main` while this was written; renumber on merge if needed.

## Context

After ADR 0802 a first render was linear in blocks but still one main-thread task: 3.4 s at 4.8 MiB, 0.7 s at 1 MiB
(docs/PERFORMANCE.md). Folio's window stayed responsive, but the page took no input, did not scroll and handled no host
message until the task ended. A CPU profile of that task: about 2.8 s of the 3.4 s was building blocks (`buildNode`:
inert document, allowlist, DOMPurify, adoption), the rest native; after it came one rendering task of about 1 s (layout
0.6 s, style 0.14 s, pre-paint 0.13 s) that ran after the page had already reported render-complete. Deserializing the
worker's answer is a separate, shorter task (about 80 ms at 4.8 MiB) that this change does not split.

Budget targeted (ADR 0801): no page task longer than 250 ms while a document up to the preview limit renders (the freeze
limit ADR 0801 sets for Folio's window, applied to the page), with JavaScript work in slices of about 10 ms so input and
host messages wait at most one slice plus one frame.

## Decision

1. **Slices.** `patch.ts` runs a patch as a generator that can pause after each built block. `startPatch` runs slices of
   `SLICE_BUDGET_MS` (8 ms) but at least `MIN_SLICE_BLOCKS` (16) blocks, so a typical document (and every existing unit
   test) still finishes in its first slice, synchronously. `patchBlocks` (used by the HTML export) runs the same steps
   to the end without pausing, so both paths produce the same DOM.
2. **Two shapes.**
   - Into an empty preview (a first render, or after the content was cleared) blocks are inserted in build order, top
     first: the first slice's blocks at once, later ones in batches at most every `FLUSH_INTERVAL_MS` (250 ms). Inserting
     after every slice cost about 1.8 s more layout and pre-paint at 4.8 MiB, because each frame after an insertion also
     walks what is already in the article; batches keep that to about 0.4 s.
   - Into a non-empty preview every new block is built first, slice by slice, outside the page; copies, removals,
     insertions and re-numbering run together in the last slice. The preview never shows a mix of the old and the new
     render. The scroll anchor and focused task box are read just before that last step, not when the patch started.
   A missing block (`MissingBlockError`) is still detected before anything is built or changed.
3. **Yielding with ordinary priority.** Between slices the page yields with `scheduler.postTask(..., { priority:
   'user-visible' })`, or a `MessageChannel` message where `postTask` does not exist. `scheduler.yield()` was tried first:
   its continuations outrank every ordinary task, so while the patch ran a task queued from outside (a Playwright
   `evaluate`, standing in for a host message) waited 1.4 s during a 1.5 MiB render. With `postTask` it waited under
   100 ms. `setTimeout` is clamped and throttled in hidden pages.
4. **Scheduling in `LivePreview`.** A sliced patch keeps the render in flight (`#inFlight`) until its last slice, so ADR
   0214's rule still holds: edits made meanwhile fold into one render after it, from its result as the worker's base, and
   only the newest version completes. The page stays `pending` until the last slice; `render.completed` and
   `data-folio-render-state="complete"` come after it. Another document, a close, `#clearContent` or dispose cancels the
   patch (the DOM keeps what it inserted, `#mounted` matches it, the worker base is dropped).
5. **Details that follow from progressive display.** The saved top line of a reopened document is restored after the last
   slice, except when the user scrolled during the render. A heading picked in the outline that is not inserted yet is
   revealed when the render finished. Task checkboxes stay disabled and refuse clicks until the render completed (the
   existing stale-render rule).

## Consequences

- Measured in Edge (`pnpm run test:perf`, same machine as ADR 0801): the longest page task during a first render fell from
  0.6 / 1.4 / 3.0 s to 59 to 85 ms / 68 to 87 ms / 131 to 191 ms at 1 / 2 / 4.8 MiB. The remaining long tasks are the frames after a batch
  (50 to 150 ms at 4.8 MiB, growing with the document) and the worker answer's deserialization. In the e2e spec (1.5 MiB)
  real key presses during the render waited at most about 70 ms.
- Time to render-complete grew: 4.8 MiB 6.6 to 6.8 s became 8.1 to 8.9 s, 1 MiB 1.24 s became 1.4 to 1.8 s. About 1 s of
  that at 4.8 MiB is layout that the unsliced path also did, but after it had reported complete. The rest is the batch
  frames, the yields giving other tasks (Monaco's background tokenization, host messages) their turn, and slices running
  somewhat slower than one long loop.
- A patch of a non-empty preview still changes the DOM in one step, so a full rewrite of a large document by an agent
  builds in slices but its last slice and the following layout are one longer task (about the unsliced layout cost).
- Changing the article's structure (wrappers, `content-visibility`) would cut the per-frame layout further but changes
  the DOM and the scroll map; not done.
- Not measured inside Folio's WebView2 (Folio.Perf launches windows, which this task could not run); `postTask` versus the
  WebView2 host's `message` events was only inferred from the Edge measurement above.
