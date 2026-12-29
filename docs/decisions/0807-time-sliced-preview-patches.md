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

## Addendum (folio-3h5 second pass, 2026-12-18): the worker answer in parts; fonts used once before the first render; content-visibility rejected

**Symptom.** After the batch-sizing change, main CI run 50392429731 (0aa7efd) failed `slicedRender.spec.ts` again: longest
task 1038 ms (limit 400 ms), longest wait for a queued task 1146 ms, longest key input delay only 89 ms, first shown 16
of 11,535 nodes. Unlike the 789 ms run (input delay 798 ms, a batch laid out in a key's task), no key waited for this task:
the spec presses keys only once blocks show, and the probe that waited 1146 ms was queued behind it. That fits a task
before or right at the first slice: the worker answer's task, or the frame that lays out the first slice. Not proven on
the runner (no trace there); the spec now prints every Long Animation Frame of 150 ms or more with its scripts and its
style and layout time, so the next failure names its frame.

**Measured locally** (Edge, CDP traces, `slicedRenderThrottled.spec.ts` at 4x and in 8x bursts of 600 ms; this machine was
lightly loaded, so the baseline is faster than the second addendum's):
- The worker answer: one `Worker.onmessage` task of 105 to 109 ms at 4x and 270 to 311 ms in bursts, deserializing the
  whole answer (11,535 blocks) plus the first slice.
- The frame after it: one layout of only 80 layout objects, 82 to 120 ms at 4x and 310 to 345 ms in bursts, nearly all of
  it text shaping that loaded fonts for the first time: `FontCache::GetFontPlatformData`, `FontDataManager` mapping five
  font files (Segoe UI, Arial, Times New Roman, Segoe UI Emoji at 12.9 MB, a CJK font), and 15
  `FontCache::FallbackFontForCharacter` lookups for the document's accented Latin, Arabic, Japanese and emoji text. Later
  documents on the same page did not pay it. (The second addendum's "no synchronous font IPC" was about the batch tasks it
  traced; this first-frame cost was not looked at then.) On a runner where the font files are cold on disk this is the
  step most likely to stretch far beyond what CPU throttling reproduces; that is a hypothesis.
- Batch frames: style 10 to 40 ms, layout 15 to 60 ms, pre-paint 9 to 38 ms, paint 5 to 28 ms at 4x, the latter two growing
  with the article (about 700 to 800 dirty objects per batch; 67,000 layout objects at the end).

**Changes.**
1. **The worker answer in parts** (`renderParts.ts`). The worker sends the blocks in messages of at most `PART_CHARS`
   (128 Ki) serialized characters, measured by the length each block key already records, and then the end of the answer
   with the last part; `workerBackend.ts` puts them together and resolves the render when the end arrives. Each part is
   its own page task. The e2e document is 22 messages (4.8 MiB: 68); Markdown under about 64 KiB is one message, as before.
   `structuredClone` of all 22 took 64 ms in Node, about 3 ms a part. Nothing else changes: the page sees the same
   `RenderResponse`, and a worker failure drops partial answers with the waiting renders.
2. **Fonts used once while the page is idle** (`fontWarmup.ts`, called from `main.ts`). A hidden, off-screen sample in the
   preview's classes (every printable ASCII character in body text, bold, italic, bold italic, six heading levels, inline
   and block code, a highlighted code block with its toolbar button font, a table, a quote, a list; plus a line of accented
   Latin, symbols, Greek, Cyrillic, Hebrew, Arabic, Devanagari, Thai, Chinese, Japanese, Korean and emoji) is laid out once
   in an idle callback (at most 1 s after start) and removed in the same task. Measured in an ad hoc throttled run (4x,
   first 4,000 characters of the e2e document, three runs each): the first frame's style and layout 114 to 130 ms without
   it, 64 to 71 ms with ASCII only, 51 to 59 ms with the scripts line; per element, the first layout of a style fell from
   5 to 14 ms to 0 to 2 ms. What remains is fallback fonts for size and weight combinations the sample does not cover.
   This moves the cost to an idle task after the page starts; it does not remove it.
3. **The e2e spec prints long frames** (diagnostics only; no assertion changed, the 400 ms limit is unchanged).

**Tried and rejected: `content-visibility: auto` on the article's blocks** (page-only stylesheet, `contain-intrinsic-size:
auto 24px`). With it, 10 of the Markdown snapshot comparisons failed (kitchen sink, mermaid, raw HTML, emoji/deflist,
light and dark, and two theme-switch cases) and `outline.spec.ts` "Split: the editor and the preview both show the
heading" failed. The containment it implies changes rendering (paint clipping at each block, margins no longer collapsing
through a block), and blocks far from the viewport keep a placeholder height, so the scroll map, outline navigation and
reveal positions are estimates until each block has been rendered once. Fixing that means re-measuring and re-styling, not
a rule; not pursued. Grouping blocks into section wrappers was not attempted: every part of the preview (the patch, the
scroll map, change marks, task toggles, the HTML export, the specs' DOM comparisons) relies on blocks being the
article's direct children.

**Result** (single runs; small samples, the machine's load varies):
| | Before (this pass, 2026-12-18) | After |
|---|---|---|
| 4x, longest task | 119, 130, 180 (traced) ms | 152 ms; 218 ms traced (the last slice, 94 ms of it forced layout for the scroll restore) |
| 4x, the worker answer task | 105 to 109 ms | below 50 ms (not among the long tasks) |
| 8x bursts, longest task | 344, 345 ms | 354 ms (light warm-up), 286 ms (final) |
| 8x bursts, worker answer task | 270 to 311 ms | 72 ms (end part plus first slice) |
| Unthrottled e2e spec | no task of 50 ms or more | none (3 runs), input delay 39 to 44 ms |
| Unthrottled rendered open, 1 MiB / 2 MiB / 4.8 MiB (`preview.spec.ts`) | 1517 / 3083 / 8164 ms (second addendum, best of 3) | 1464 / 2951 / 7991 ms (one run); longest task 0 / 0 / 150 ms; budgets passed |

The longest task under bursts is now a batch frame (style and layout 200 to 250 ms at 8x); the worker answer and the
first frame no longer lead. **Limits:** a batch frame (up to about 130 ms at 4x late in the render) and the last slice
(180 to 218 ms at 4x, most of it the forced layout for the scroll restore) remain single tasks; a momentary slowdown of
eight times or more during exactly those can still pass 400 ms. Whether the CI failure was the font step is unproven until the spec's new frame log shows it.

**Platforms.** Page TypeScript only; no host, bridge or Core change. Windows (WebView2): as measured. macOS and the iOS
companion (WKWebView, ADR 0842): `Worker` and `postMessage` with structured clone are standard, so the parts work
unchanged. WKWebView has no `requestIdleCallback`; `warmPreviewFontsWhenIdle` falls back to `setTimeout(0)`, which runs the
warm-up soon after start instead of in idle time. The warmed fonts are whatever the preview's CSS families and the
system's fallback resolve to there (`-apple-system` and Apple's fallback fonts); the cost profile was not measured on
WebKit. `content-visibility` (supported by recent WebKit; not verified here) is not used.

## Addendum (folio-3h5 third pass, 2026-12-19): which animation-frame callback forced the layout; the last slice reads no layout

**Symptom.** CI run 50427767038 (4363ed5), attempt 1, with the fourth addendum's frame log: longest task 702 ms, longest
wait for a queued task 714 ms, key input delay 38 ms, first shown 23 of 11,535 nodes. Two frames of 150 ms or more, in this
order: a 1397 ms frame running a `setTimeout` callback (48 ms) and a `FrameRequestCallback` (requestAnimationFrame) of
1347 ms, 1333 ms of it forced style and layout; then a 711 ms frame running one `Worker.onmessage` (10 ms) followed by 701 ms
of the frame's own style and layout. The 702 ms long task matches the second frame (its rendering), not the first; why the
Long Tasks API reported no 1347 ms task for the first frame is not known.

**Which requestAnimationFrame callbacks run during a first render.** Every place that can run in an animation frame on the
preview path was checked:
- The preview's own: `#scheduleSaveTopLine` (on scroll) returns before building the scroll map while a first render runs (no
  `#mountedDocId`, no mounted blocks yet); `ScrollSync` runs only in Split mode and is disabled until the preview has
  content; neither runs in the e2e scenario (Rendered mode, no scrolling). Change marks, the outline, fragment reveal and
  the view-state restore (folio-a8y) read layout in their own calls, not in animation frames; `monacoAdapter.whenRendered`
  (two frames, no reads) is not used here. The font warm-up runs in an idle callback.
- Measured: every `requestAnimationFrame` callback of the page was wrapped (an ad hoc spec, not committed) during the e2e
  scenario, unthrottled and at 4x. The only callbacks of 2 ms or more were Monaco's coordinated view rendering
  (`scheduleCoordinatedRendering` -> `_scheduleRender`), the hidden editor's view drawing what its background tokenization
  of the 1.5 MiB model changed. The longest, 113 to 132 ms at 4x, ran in the frame right after the mode switch, after the
  `setTimeout` that sends the render request to the worker: the same composition as the CI frame. Locally its forced layout
  was 9 to 10 ms; in a CPU profile of the 1.5 s after the mode switch at 4x, Monaco's `_onRenderScheduled` (that callback)
was 86 ms and background tokenization 449 ms.

So the CI frame's callback was, most likely, Monaco's view rendering, and its 1333 ms of forced style and layout was
whatever the page had left dirty at that moment (the mode switch: editor pane hidden, preview pane shown, still empty). Why
that cost 1333 ms on the runner and under 10 ms here is not explained; first use of fonts on a runner whose font files are
cold is the leading hypothesis for both CI frames (the second is the first slice's layout, as in the fourth addendum). Not
proven: the frame log now names each script exactly (below), and places it in time.

**Tried and dropped:** replacing Monaco's `automaticLayout` with a resize observer that ignores the hidden pane's 0 x 0
size (so the hidden editor is not laid out and wrapped again at width 0). The long Monaco callback after the mode switch
was unchanged (114 ms at 4x), so the resize was not its cause; the change was reverted.

**Changes.**
1. **The last slice reads no layout when nothing is restored** (`preview.ts`). The check "did the user scroll while the
   sliced render ran" read `scrollTop` in the last slice's task, which forced a layout of everything that slice inserted
   for every sliced render (88 ms of a 137 ms task at 4x this pass; 94 ms in the fourth addendum's trace). It is now a
   function that `#restoreScroll` calls only when a saved position would be restored; that path builds the scroll map,
   which needs the same layout, so it costs one layout instead of two. Behaviour is unchanged: without a saved position
   nothing was set before either; with one, the same comparison decides.
2. **Sharper diagnostics.** `slicedRender.spec.ts` prints, for each long frame, its start from the mode switch, and for
   each script its function name, file and character position (an anonymous bundle callback has no name, the position
   names it); the start of the longest task; and when the font warm-up ran and how long it took. `fontWarmup.ts` records a
   User Timing measure (`folio-font-warmup`) for that. `slicedRenderThrottled.spec.ts` prints the file and position too.
   No assertion changed; the 400 ms limit is unchanged.

**Result** (single runs; small samples):
| | Before (this pass) | After |
|---|---|---|
| 4x, longest task | 152, 189 ms (one frame: last slice task 137 ms, 88 ms forced) | 206 ms (a batch frame: 185 ms style and layout, no forced layout in any long frame) |
| 8x bursts of 600 ms, longest task | 286, 354 ms (fourth addendum) | 291, 317 ms |
| Unthrottled e2e spec | no task of 50 ms or more (fourth addendum) | 0 ms and 60 ms (two runs); warm-up 86 ms, 220 ms before the mode switch |

The forced layout left the last slice; the longest task did not clearly fall, because the longest tasks are now batch
frames whose style and layout the browser does in the frame anyway. **Limits:** this does not address the two CI frames
themselves (a forced layout of 1333 ms inside Monaco's callback, a first-slice layout of 701 ms). If the next failure's
log shows the warm-up ran before them, the font hypothesis is wrong; if it shows the warm-up had not run, or ran long, the
fix is to make sure it runs (and finishes) before the first render's first slice. Stopping the hidden editor's background
tokenization and view rendering in Rendered mode (detaching its model) would remove Monaco's callbacks from the render
entirely, but changes model and view-state handling; not done.

**Platforms.** Page TypeScript only; no host, bridge or Core change. Windows (WebView2): as measured. macOS and the iOS
companion (WKWebView, ADR 0842): the lazy scroll check is plain DOM and behaves the same. `performance.measure` with a
start and end option is supported by current WebKit; the warm-up records it only when `performance.measure` exists. The
Long Animation Frame entries the spec reads are Chromium-only; the spec runs in Edge only.

## Sixth addendum (folio-3h5 fourth pass, 2026-12-22): the slow frame is the first slice's, and the font warm-up missed the bold and italic fallback fonts

**Symptom.** Main CI run 50954525646 (documentation-only commit): longest task 1109 ms, starting 2992 ms after the mode
switch; one 1119 ms frame with a `Worker.onmessage` of 10 ms (forced layout 0) and 1108 ms of style and layout; longest key
input delay 44 ms; first shown 25 of 11,535 nodes; font warm-up run 879 ms before the mode switch, for 180 ms.

**Which frame it is.** The first slice's, not the last. The worker message that ends the answer resolves the render, and
the patch runs its first slice in that same task (`workerBackend.ts`, `startPatch`): 10 ms is that slice (8 ms budget). The
spec saw 25 nodes when its probe came back after 1121 ms, and no key waited, because keys are pressed only once blocks show.
A trace of the whole render (4x) agrees that nothing lays out the whole article at the end: every batch frame lays out about
630 to 1,020 dirty objects, the last one 101 of 67,899. The frame out of line is the first: 80 objects in 50 ms, against
29 ms for the 691 objects after it. Runs 50392429731 (16 nodes shown, input delay 89 ms) and 50427767038 (its 711 ms frame:
23 nodes, one 10 ms worker message) have the same shape.

**What it does.** 48 of those 50 ms are text shaping, and most of that is fonts: the layout mapped four font files (Segoe
UI, Arial, Times New Roman, Segoe UI Emoji), although the warm-up had finished. Keeping the warm-up's sample in the page,
or forcing a garbage collection, changed nothing, so the fonts had not been dropped. They were other fonts: the warm-up
showed Arabic, Chinese, Japanese, Korean and emoji only in regular body text, and the browser looks a fallback up per weight
and slant. Laying out one style and script at a time after the warm-up showed it: the first emoji in `strong` maps the four
files above in bold, the first Japanese word there Microsoft YaHei in bold, `em` the same in italic plus Tahoma, inline code
Cascadia Code. The e2e document starts with a heading that has an emoji and an Arabic word.

**Why it takes a second on the runner is inferred, not traced.** Mapping a file and looking up a font wait for the disk and
for the browser process, which CPU throttling does not slow, so no throttled run here reproduced it. What
supports it: in five CI runs the log has another slow frame, most likely Monaco's first drawing of the document, with 105
to 1333 ms of forced layout; traced here, Monaco's layout after opening the document also maps three font files, and takes
8 ms. (The failing run has one more frame, 319 ms with no forced layout, that this does not explain.)

**Change** (`fontWarmup.ts`). Every weight, slant and heading size and the code styles now show the other scripts too. The
sample is laid out in 84 small parts, each mapping two font files at most here: first the families the browser goes through
for a character it has not found, each alone, then each group of scripts. An idle callback lays out parts while it has at
least 15 ms of idle time left, and always one, so a part that waits for a cold file ends its task. The order is body text,
bold, headings, inline code, italic, code tokens, bold italic. A first version with 13 larger parts was dropped: in the e2e
spec most of them ran after the mode switch, where one part mapping five cold files could have been the next long task.

**Check.** `tests/e2e/fontWarmup.spec.ts` traces a first render of a short document with those scripts in every style, and
asserts that no font is looked up by family and no font file is mapped between the mode switch and the frame after
render-complete. It counts, it does not time. With the other scripts in body text only it fails: it listed 22 font lookups with the earlier sample, 9 with the new parts
reduced to Latin text.
`slicedRender.spec.ts` is unchanged, its 400 ms limit included.

*(2026-12-22, after CI run 51103315149 failed this check once)* The browser may drop one set of fallback fonts when it collects
garbage between the warm-up and the render, and maps those four files again: with a forced collection 9 of 16 runs, the same with
the sample left in the page, so Folio cannot prevent it. The files were read moments before, so this should cost little. The spec now
measures up to three times, each in a new renderer process, and one of them has to map nothing. Dropped fonts come and go; a style or
script missing from the warm-up fails all three (tried with all scripts missing, and with bold italic missing).

*(2026-12-29, after CI run 52616298280 mapped the four files again in all three attempts)* The spec no longer counts attempts. On
a busy runner the browser drops those fonts most of the time, also without a full garbage collection: 14 of 18 renders on GitHub's
Windows machines with four busy processes beside them, and none of 36 on calm ones. Now the page lays out one line of body text in
the task that starts the render, which has the browser keep those fonts or get them back; the render must then map nothing, in one
attempt. A second test forces a collection first. Each of seven gaps put into the warm-up for a trial fails both tests.

**Result** (Edge, 4x, the 1.5 MiB document; two runs before, two after):
| | Before | After |
|---|---|---|
| First slice's layout, 80 objects | 47, 55 ms | 7, 8 ms |
| Font files mapped in it | 4 | 0 |
| Font files mapped in the whole render | not counted | 0 |
| Warm-up, unthrottled | one task of about 80 ms | 84 parts, 15 ms at most, about 330 ms together |

**Limits.** The cost moves, it does not go away: a runner with cold fonts pays it in the idle parts, and a part that maps
a cold file can itself be long there, also after the mode switch: in the e2e spec here body text and bold were done before
it, the rest within about 720 ms after it, while the worker rendered. A render that starts before the parts it needs have
run still pays for them. Characters whose fallback font is none of the sample's (other scripts)
are not covered. Monaco's own first use of fonts is not changed. That the CI failure ends is not proven until CI has run
this for a while.

**Platforms.** Page TypeScript only; no host, bridge or Core change. Windows (WebView2, same engine as Edge): as measured.
macOS and the iOS companion (WKWebView, ADR 0842): without `requestIdleCallback` each part is a `setTimeout(0)` task of its
own; the fallback fonts there are Apple's, and the cost was not measured. The check reads Chromium trace events, so it runs
in Edge only.
