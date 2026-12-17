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

## Addendum (folio-kwn, 2026-12-17): the frame that ends a long first render

**Symptom.** `tests/e2e/slicedRender.spec.ts` (1.5 MiB) failed on CI now and then with a longest task of 506 ms (limit
400 ms); locally it measured 64 to 101 ms.

**Reproduced** with Chromium's CPU throttled 6x (CDP `Emulation.setCPUThrottlingRate`) in
`tests/perf/slicedRenderThrottled.spec.ts` (part of `test:perf`). Before the fix, 8 interleaved runs: longest task 234, 234,
244, 249, 384, 399, 425, 475 ms (two over 400 ms; earlier runs up to 459 ms, 546 ms while tracing).

**Attributed** with Long Animation Frame entries and a CDP trace with invalidation tracking. Every outlier was the same
frame: the one right after the last slice.
- The last slice's task (about 200 ms at 6x): the last batch inserted, then `#patched`. Its 104 to 127 ms of forced style
  and layout come from reading the scroll position for the restore, after the last batch went in.
- The next task (384 to 546 ms at 6x) is no script at all: Blink's rendering update (style 122 ms, layout 136 ms of 2,028
  dirty objects, pre-paint 118 ms, paint 57 ms in a traced run, against about 45 / 70 / 65 / 28 ms for an ordinary batch
  frame). The invalidations behind the extra work were made by `#patched` in that last task:
  `AsyncBlockHost.run` built the toolbar of every code block of the document at once (253 toolbars, 759 buttons added to
  layout), and `#syncTasks` enabled 1,047 task checkboxes (style recalc of each).
- Not the cause: the worker answer's deserialization plus the first slice (one `Worker.onmessage` task, 188 to 212 ms at
  6x), the 16-block minimum slice (most slice tasks 13 to 34 ms at 6x; some, likely those that insert a batch, 85 to
  166 ms, not broken down further), and the batch frames (about 230 to 290 ms at 6x, growing with the document, as
  recorded above).

**Fix.** A progressive patch reports each batch it inserts (`startPatch`'s `onInsert`), and `LivePreview` mounts that
batch's async blocks then (`AsyncBlockHost.mountWithin`): the code toolbars arrive with their blocks, spread over the batch
frames. `#patched`'s `run` counts the blocks mounted early (their errors and pending waits included) and mounts whatever is
left; render-complete still waits for every block as before. `reset` (content cleared) drops the early ones. Task
checkboxes still change state only when the render completed (unchanged rule).

**Result** (same machine, interleaved with the old build, 8 runs each at 6x): longest task 219 to 259 ms, median 230 ms
(before 234 to 475 ms, median 316 ms); the end-of-render frame fell from 585 to 632 ms to 286 to 304 ms; longest wait for a
queued task 406 to 441 ms (before up to 680 ms). Unthrottled, render-complete is unchanged within noise (4 interleaved
rounds, medians: 1 MiB 1555 ms before, 1566 ms after; 4.8 MiB 8764 ms before, 8844 ms after); the e2e spec passed 10 of
10 with a longest task of 64 to 101 ms. What is left under 6x is the per-frame cost of a long article (layout, pre-paint
and paint walk all of it) and the worker answer's task; the `content-visibility` note above still applies.
