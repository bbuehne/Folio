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

## Addendum (folio-3h5, 2026-12-18): batches sized by building time

**Symptom.** Main CI run 50244715793 (0.9.11 candidate, no web change since 0.9.10): `slicedRender.spec.ts` longest task
789 ms (limit 400 ms), with a longest wait for a queued task of only 203 ms and a longest key input delay of 798 ms. In the
36 CI runs of that spec read for this (17 workflow runs, both attempts where there were two), the longest task was 67 to
103 ms in 33 runs, 125 and 168 ms once each, 463 ms once (50202873516) and 789 ms once. Every one ran beside
`sanitize.spec.ts` (the XSS corpus) in the other Playwright worker of the 4-vCPU runner.

**What the long task is.** Locally, in a CDP trace of the same scenario (unthrottled): every main-thread task of 30 ms or
more during the render is the style, layout tree and layout of the batch just inserted (46 to 85 ms; Layout reports about
12,000 to 16,000 dirty objects per batch), either in the frame or, when a key arrives first, in the key's own task (the
keyboard event forces style and layout before it is dispatched). So the input delay of a key pressed after an insertion
is about the batch's rendering time, which is why the CI logs show input delay close to the longest task in almost every
run (72/76, 71/70, 78/87 ms ... 789/798 ms). The failing run's other numbers (whole test 10.0 s, the usual 9 to 18 s;
longest wait 203 ms) say the CPU was not slow for the whole render: one batch, built at full speed, was laid out while the
runner slowed the page for a moment, about eight times. No major garbage collection on the main thread was seen in the
render, even with `--js-flags=--single-threaded-gc` (largest pause 20 ms); no synchronous font IPC appeared in the traces.
Not proven on the CI runner itself (no trace there).

**Cause in the code.** The rendering of a batch is browser work the slicing cannot split, and its size was set by wall
time: a batch was whatever the slices built in 250 ms. That made it about 75 ms on any machine (rendering a block costs a
roughly fixed fraction of building it), leaving the 400 ms limit about a 5x margin against a momentary slowdown. Measuring
it in wall time also had a second fault, found while trying a shorter interval: when a batch's frame takes about as long
as the interval (Chromium throttled 4x with a 125 ms interval; 6x with 250 ms) the next slice already finds the interval
over and flushes again, so nearly every slice inserts its own few blocks and each pays the frame's document-wide part
again. A 125 ms wall-time interval tried first made a 4x-throttled render take 34 to 68 s with 191 to 472 tasks of 50 ms
or more (10 runs), against 15 to 31 s and 67 to 143 tasks for the 250 ms build earlier the same day (the machine's load
differed between those runs, so the size of the difference is not exact; the old build's 6x runs below show the same
effect, and a Vitest case reproduces it deterministically).

**Fix.** `startPatch` counts the slices' own time since the last insertion and inserts a batch when it reaches
`FLUSH_BUILD_MS` (60 ms) of building, not after an interval of wall time. The first slice's blocks still show at once. A
batch is then about the same amount of rendering whatever the CPU and however long the frames between slices take, and
the number of batches no longer grows when frames are slow. 60 ms of building is about half of what a 250 ms wall-time
batch held on the development machine. The adaptive batch of branch `worktree-agent-abdda6e6197584957` (folio-kwn, not
merged) sized batches from a measured frame cost with a 100 ms target, which on these machines never acted; this change
does not measure frames.

**Result** (development machine, Edge, interleaved old/new builds; the machine carried other load during these runs, so
absolute times vary between rounds):
- Unthrottled, rendered open time (`tests/perf/preview.spec.ts`, 3 rounds): no main-thread task of 50 ms or more during
  the render at 256 KiB and 1 MiB (old build: 74 to 95 ms) and 53 ms at most at 2 MiB (old: 80 to 101 ms). Best of 3:
  1 MiB 1504 ms old, 1517 ms new; 2 MiB 2978 ms, 3083 ms; 4.8 MiB 7857 ms, 8164 ms (about 1 to 4 percent; the spread
  between rounds was larger than that).
- 4x throttle, the slicedRender scenario (`tests/perf/slicedRenderThrottled.spec.ts`, 10 interleaved runs each): longest
  task old 167 to 352 ms (median 188 ms), new 157 to 289 ms (median 199 ms), no run over 400 ms in either: no gain at
  4x. The longest task at 4x is mostly the worker answer's task (deserialization plus first slice, 130 to 200 ms), which
  this change does not touch. Render took longer:
  median about 22.4 s old, 26.6 s new (more, smaller batches, each frame paying the document-wide part 4x slower).
- 6x throttle (4 interleaved runs each): render 90.7 to 107.4 s old, 69.5 to 71.7 s new (the old build's batches
  degenerated as described above); longest task 367 to 541 ms old, 352 to 434 ms new.
- Bursts (`FOLIO_THROTTLE_BURST=8,600`: unthrottled, with 600 ms bursts of 8x CPU throttling at random times, standing in
  for a runner that slows the page for a moment), 10 interleaved runs each: longest task old 818 to 2730 ms (median
  about 1600 ms), new 596 to 1106 ms (median about 810 ms). CDP applies a throttling change only between main-thread
  tasks, so a burst lasts at least as long as the slowed task it caught; this exaggerates every long task but treats both
  builds alike.
- The e2e spec (`slicedRender.spec.ts`, unthrottled, 10 runs): no task of 50 ms or more in 9 runs, 58 ms in one (before
  this change 64 to 101 ms locally, 67 to 103 ms on CI); longest key input delay 33 to 49 ms.

**Limits.** A batch's rendering is still one task (now about 35 to 50 ms on the development machine, close to that on CI);
a slowdown of more than about eight times during exactly that task would still exceed 400 ms, as would the worker
answer's task under a slowdown of more than about ten times. Splitting those needs the structural changes noted above
(`content-visibility` or grouping blocks so a frame does not walk the whole article; delivering the worker's answer in
parts), not attempted here.

## Addendum (folio-as6, 2026-12-18): a cancelled first render no longer holds back the next one

A progressive first render mounts each batch's async blocks as it inserts the batch (`AsyncBlockHost.mountWithin`,
folio-kwn), and the blocks stay in a carried `BlockRun` until the next `run`, whose result (and so the render-complete
signal, `data-folio-render-state`) counts them. If the render was cancelled without the preview being cleared, those
blocks left the document but stayed in the carried run: the next render's completion waited for them, and a block
that never settled only ended at the 10 s pending timeout, as an error.

`run` now prunes the carried run first: blocks no longer inside the root being run are forgotten (not counted, not
awaited, their errors not added). Their work still runs out unobserved. `BlockRun` keeps the counted elements for this;
the counts are otherwise unchanged. Test: `asyncBlocksPage.test.ts` ("drops carried blocks that left the document").

**Platforms.** Same on WebView2 and WKWebView: the change is page TypeScript using only `Node.contains`; no host,
bridge or platform API is involved.
