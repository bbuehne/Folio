# Performance

How fast Folio is, how it was measured, and how to measure it again. Budgets: ADR 0801. All numbers here come from **one
machine**; they show where time goes and catch regressions, they do not predict a slower PC.

## Machine and build

| | |
|---|---|
| CPU | AMD Ryzen 9 9900X, 12 cores / 24 logical processors |
| Memory | 94 GiB |
| OS | Windows 11 Pro 10.0.26200 |
| WebView2 Runtime | 158.0.4370.61 |
| .NET SDK | 10.0.302 |
| Node | 24.18.0 |
| Build | `dotnet build Folio.slnx -c Release` (framework-dependent, JIT with tiered compilation; no ReadyToRun) |
| Date | 2026-12-11, M8 (folio-8gx.1, folio-3ep, folio-fh3) |

The disk is a local NVMe SSD and every input file was just written, so file reads are from the OS cache: "cold" below means
a new data folder (new WebView2 profile, no settings, no session), not a cold disk.

## How to rerun

**Folio, end to end** (`tools/Folio.Perf`; launches Release `Folio.exe` with `--automation`, `FOLIO_NO_ACTIVATE=1` and
temporary data folders, so it does not take focus or touch your app data):

```bash
dotnet build Folio.slnx -c Release
dotnet tools/Folio.Perf/bin/Release/net10.0-windows/Folio.Perf.dll \
  --exe src/Folio.App.Wpf/bin/Release/net10.0-windows/Folio.exe --out perf.md
# options: --cores N (pin to N logical processors), --warm-runs N (default 3), --quick (no 50 MB files),
#          --no-spare-run (skip the pass with the spare editor off), --keep-temp
```

A full run launches Folio **19 times** (4 startups, 1 open-set process, 6 forwarded opens, 1 spare-off process with 6
forwarded opens, 1 memory process) and takes several minutes (most of it the 50 MB files); `--cores 2 --warm-runs 1` launches it 17
times. Inputs are generated into a temporary folder with `tools/largefile/generate-large.mjs`; nothing under `fixtures/` is
read. The report is Markdown; the console shows the same lines as they are measured.

What it measures and how:

- **Times** come from Folio's own log (`Editor of {Title} rendered {Ms} ms after creation`, written when the page reports
  render-complete) and from the automation channel (`openWindow` then `waitRendered`, which waits on the same signal). No
  fixed sleeps, except a 1.5 s pause before each forwarded new tab so the pre-warmed spare can be created, as it would be
  between a user's clicks.
- **Freezes** are measured from outside: a thread sends `WM_NULL` to Folio's window with `SendMessageTimeout` every 10 ms
  and records how long each round trip took ("UI max").
- **Memory** is private bytes of `Folio.exe` plus every `msedgewebview2.exe` below it in the process tree, after 3 s of
  settling.
- **`--cores N`** sets the harness's processor affinity before launching Folio (children inherit it, and the report
  shows the WebView2 processes' affinity mask) and sets `DOTNET_PROCESSOR_COUNT=N`.

**The web layer in Edge** (Playwright, `msedge` channel, the fake host; Edge is the engine WebView2 embeds):

```bash
pnpm --dir src/Folio.Web run build
pnpm --dir src/Folio.Web run test:perf    # tests/perf/*.spec.ts, about 5 minutes (2 of them the 6x-throttled sliced render)
```

Neither is part of `ci`, the Playwright e2e run or a milestone gate. Their assertions are about ten times the measured
values and exist to catch a regression of the size fixed below.

## Budgets and results (Release, all 24 logical processors)

"Before" is the start of M8 (commit ec9d0a7 plus the harness); "after" is after ADR 0802, 0803 and 0804. Where a row has one
number it did not change.

### Startup (process start, one 4 KiB Markdown file on the command line)

| | Budget | Before | After |
|---|---|---|---|
| Cold (new data folder): first window | | 974 ms | 980 ms |
| Cold: first render | 2.5 s | 1707 ms | 1861 ms |
| Warm: first window | 1.0 s | 713 ms (1 run) | 756 to 820 ms (3 runs) |
| Warm: first render | 2.0 s | 1454 ms | 1486 to 1615 ms |
| Editor creation to render (first editor, new WebView) | | | 600 to 760 ms |
| UI thread, longest message during startup | 250 ms | | 88 to 102 ms |

Startup did not change with the fixes; the differences are run-to-run noise (the before run had one warm start).

### Opening a file in a new window (open request to render-complete)

A new window has no spare editor, so every row includes creating a WebView2 (editor creation to render of a small file is about 600 ms of that).

| File | View | Budget | Before | After | UI max (after) |
|---|---|---|---|---|---|
| Markdown 4 KiB | Rendered | 1.0 s | 592 ms | 629 ms | 85 ms |
| Markdown 100 KiB | Rendered | 1.0 s | 794 ms | 795 ms | 87 ms |
| Markdown 1 MiB | Rendered | 2.5 s | 2937 ms | 2185 ms | 39 ms |
| Markdown 4.8 MiB | Rendered | 10 s | **59539 ms** | 7467 ms | 42 ms |
| CSV 1 MiB | Rendered (2,000-row table) | | 638 ms | 672 ms | 84 ms |
| CSV 4.8 MiB | Rendered | | 878 ms | 938 ms | 44 ms |
| HTML 5 KiB | Rendered | 1.0 s | 480 ms | 596 ms | 90 ms |
| HTML 1.1 MiB | Rendered | | 534 ms | 774 ms | 91 ms |
| HTML 5.3 MiB (above 5 MiB) | before: Rendered; after: Raw | | 1040 ms | 848 ms | 57 ms |
| Markdown 50 MiB | Raw (above the limit) | 5 s | 2151 ms | 1901 ms | 55 ms |
| CSV 50 MiB | Raw | 5 s | 1926 ms | 1865 ms | 53 ms |
| HTML 55.8 MiB | before: Rendered; after: Raw | 5 s | **21520 ms** | 2226 ms | 46 ms |

The 50 MB "before" values are from the run after ADR 0802 (the first run used `--quick`). In every run the longest UI
message stayed under 110 ms: Folio's window never froze, even during the 60 s render; the editor page was busy, not the
shell.

### New tabs and tab switches (one window, a second launch forwards a 4 KiB or 100 KiB file)

| | Budget | Spare on (default) | Spare off |
|---|---|---|---|
| Launch to rendered, median / max of 6 | 600 ms median | 400 / 486 ms | 637 / 722 ms |
| Editor creation to render, median | | 256 ms (6 of 6 from the spare) | 499 ms |
| Switch to a live tab, median / max of 7 | 100 / 250 ms | 48 / 63 ms | 47 / 61 ms |

The forwarded open includes starting a second `Folio.exe` that hands the path to the running one. The spare saves about
240 ms per new tab in Release (folio-fh3); the Debug measurement in ARCHITECTURE 4.5 was 336 to 447 ms without it and 53 to
194 ms with it, from a tab click rather than a second launch.

### Memory (private bytes; Folio plus its WebView2 processes)

| State | Budget | Before | After | Folio | WebView2 |
|---|---|---|---|---|---|
| Idle, one empty window | 250 MiB | 146 MiB | 146 MiB | 146 MiB | 0 |
| 1 rendered tab (100 KiB Markdown) | 700 MiB | 600 MiB | 600 MiB | 168 MiB | 432 MiB |
| 8 tabs, each shown once | 2 GiB | 1765 MiB | 1749 MiB | 177 MiB | 1573 MiB |
| 20 tabs, each shown once (8 live editors) | 2.5 GiB | 2034 MiB | 1953 MiB | 211 MiB | 1742 MiB |
| 1 tab, 50 MiB Markdown (raw) | Folio 1.5 GiB | 3333 MiB (Folio 2439) | 1749 MiB (Folio 1039) | 1039 MiB | 710 MiB |

Per rendered tab the WebView2 renderer costs about 150 MiB; the live-editor cap (8) is what stops 20 tabs from costing
3 GiB. The Folio process's own growth for a 50 MB file is the text in Core (100 MB as UTF-16), the editor's copy sent to the
page, and garbage that the GC has not collected yet: in the in-process probe a full GC brought the managed heap back to
102 MiB after `doc.open` (ADR 0803). Folio's private bytes stay high for a while after large documents are closed (1.7 GiB
after the three 50 MB windows had closed) because nothing forces a gen-2 collection in an idle process; this is not a leak
(the next large allocation reuses it) but it is visible in Task Manager. Not changed.

### The web layer in Edge (`pnpm run test:perf`)

Rendered first open of generated Markdown (fake host, so no WebView2 creation; longest main-thread task from the Long Tasks
API):

| Size | Before | After | Longest task (after) |
|---|---|---|---|
| 256 KiB | | 0.55 s | 184 ms |
| 1 MiB | | 1.4 s | 732 ms |
| 2 MiB | 23.8 s | 2.9 s | 1354 ms |
| 4.77 MiB | | 7.4 s | 3434 ms |

Split view, keystroke to updated preview (median of 3): 100 KiB 82 ms (SPEC 5.2 target 150 ms), 1 MiB 678 ms, 2 MiB
1486 ms. The worker's parse is linear at about 1.2 to 1.5 s per MiB.

#### Time-sliced first render (folio-8gx.8, ADR 0807)

Same machine, 2026-12-12, `pnpm run test:perf` (`preview.spec.ts`), Edge (msedge channel) with the fake host. "Before" is
commit acc3cf5 rebuilt and measured in the same session (2 runs), "after" is folio-8gx.8 (3 to 5 runs); ranges are over
the runs. Another agent was using the desktop at the same time, so single runs varied by up to 25 percent.

| Size | Rendered, before | Rendered, after | Longest task, before | Longest task, after |
|---|---|---|---|---|
| 256 KiB | 0.49 to 0.51 s | 0.60 to 0.70 s | 164 to 165 ms | 0 to 57 ms |
| 1 MiB | 1.24 to 1.26 s | 1.43 to 1.78 s | 602 to 617 ms | 59 to 85 ms |
| 2 MiB | 2.86 to 2.92 s | 3.26 to 4.12 s | 1362 to 1401 ms | 68 to 87 ms |
| 4.77 MiB | 6.60 to 6.80 s | 8.13 to 8.92 s | 2969 to 3044 ms | 131 to 191 ms |

("0 ms": no task reached the Long Tasks API's 50 ms threshold.) Split view, keystroke to preview, after: 100 KiB 81 to 82 ms,
1 MiB 635 to 763 ms, 2 MiB 1194 to 1875 ms (before, same session: 80 to 81, 633 to 646, 1447 to 1451 ms); a keystroke
patch builds one block and finishes in its first slice, so these differ only by noise.

What the numbers mean:
- **Responsiveness.** The first patch no longer blocks: it builds for 8 ms, then yields with an ordinary-priority task
  (`scheduler.postTask`). In `tests/e2e/slicedRender.spec.ts` (1.5 MiB, 11,535 top-level nodes) a task queued from outside
  waited at most 86 to 90 ms and real key presses during the render had an input delay of 57 to 70 ms (with the slice
  budget set to 10^9 ms, i.e. one task as before: the queued task waited 1,464 ms, the longest task was 1,073 ms, and the
  spec failed). The longest tasks left at 4.8 MiB are the frames after
  a batch of blocks is inserted (layout and pre-paint, 50 to 150 ms, growing with the document) and the worker answer's
  deserialization (about 80 ms); the Monaco `doc.open` task of the editor (about 140 ms) comes before the render.
- **Total time.** Render-complete comes 15 to 30 percent later. About 1 s of that at 4.8 MiB is layout the unsliced path
  also did, in one task right after it had reported complete (trace: 977 ms, layout 609 ms). The rest: the frames after
  each 250 ms batch (layout plus pre-paint 1.2 s against 0.74 s in one go), slices running somewhat slower than one long
  loop (3.1 to 3.5 s of slice time against about 2.8 s), and other tasks (Monaco's background tokenization of the hidden
  editor) getting their turn between slices.
- **Top first.** The first slice's blocks are in the page within the worker answer's task; later ones arrive every 250 ms.
- **Not measured in Folio.** `tools/Folio.Perf` launches Folio windows and was not run for this change (another agent
  owned the desktop); the Folio-side open times above (Markdown 1 MiB 2185 ms, 4.8 MiB 7467 ms) are from before it.

#### The end-of-render frame on a slow machine (folio-kwn, ADR 0807 addendum)

Same machine, 2026-12-17, Edge (msedge channel), fake host. `tests/perf/slicedRenderThrottled.spec.ts` runs the
`slicedRender` e2e scenario (1.5 MiB) with Chromium's CPU throttled 6x, which reproduces the CI outlier (longest task over
400 ms). Old and new builds were swapped between rounds (interleaved) to control machine drift.

| 6x throttle, 8 runs each | Before | After |
|---|---|---|
| Longest task (Long Tasks API) | 234 to 475 ms, median 316 ms, 2 runs over 400 ms | 219 to 259 ms, median 230 ms |
| Frame that ends the render (Long Animation Frame) | 585 to 632 ms | 286 to 304 ms |
| Longest wait of a queued task | 389 to 680 ms | 406 to 441 ms |

The outlier was the rendering update after the last slice: `#patched` built every code block's toolbar (253 here) and
enabled every task checkbox (1,047) in one task, and the next frame styled and laid them out (a traced run: style 122 ms,
layout 136 ms, pre-paint 118 ms at 6x). Toolbars are now mounted batch by batch as a first render inserts them. The
longest tasks left at 6x are ordinary batch frames and the worker answer's task (deserialization plus the first slice,
188 to 212 ms).

Unthrottled render-complete (`preview.spec.ts`, rendered view open time, 4 interleaved rounds, medians): 1 MiB 1555 ms
before, 1566 ms after; 4.8 MiB 8764 ms before, 8844 ms after (within run-to-run spread: 8738 to 8836 against 8805 to 8952);
longest task at 4.8 MiB 155 to 185 ms before, 129 to 158 ms after.

#### Batches sized by building time (folio-3h5, ADR 0807 second addendum)

Same machine, 2026-12-18, Edge, fake host, old and new builds interleaved; the machine carried other load during these
runs, so absolute times vary between rounds. A progressive first render now inserts a batch after 60 ms of slice time
(`FLUSH_BUILD_MS`) instead of after 250 ms of wall time. The batch's style and layout (the longest task of a first render
on an unloaded machine, and the 789 ms task of CI run 50244715793) is about half as long, and slow frames no longer make
every slice insert its own batch.

| Measurement | Old (250 ms wall time) | New (60 ms of building) |
|---|---|---|
| Unthrottled, longest task during the render, 256 KiB / 1 MiB / 2 MiB (3 rounds) | 74 to 95 / 81 to 93 / 80 to 101 ms | none of 50 ms or more / none / 53 ms at most |
| Unthrottled, rendered open time, best of 3: 1 MiB / 2 MiB / 4.8 MiB | 1504 / 2978 / 7857 ms | 1517 / 3083 / 8164 ms |
| 4x throttle, slicedRender scenario, longest task (10 runs each) | 167 to 352 ms, median 188 | 157 to 289 ms, median 199 |
| 4x throttle, render time (median of 10) | about 22.4 s | about 26.6 s |
| 6x throttle, render time / longest task (4 runs each) | 90.7 to 107.4 s / 367 to 541 ms | 69.5 to 71.7 s / 352 to 434 ms |
| 8x bursts of 600 ms at random times (10 runs each), longest task | 818 to 2730 ms, median about 1600 | 596 to 1106 ms, median about 810 |

At 4x and 6x the longest task is mostly the worker answer's task (deserialization plus the first slice), which this
change does not touch. Burst mode (`FOLIO_THROTTLE_BURST=<rate>,<ms>` in `slicedRenderThrottled.spec.ts`) exaggerates
long tasks because CDP changes the throttling rate only between main-thread tasks.

#### The worker answer in parts and fonts used ahead (folio-3h5 second pass, ADR 0807 fourth addendum)

Same machine, 2026-12-18, Edge, fake host, lightly loaded. After CI run 50392429731 failed with a 1038 ms task that no key
waited for (input delay 89 ms), two first-render tasks were attributed in traces at 4x: the worker answer (deserializing
all 11,535 blocks plus the first slice, 105 to 109 ms) and the first frame (a layout of 80 objects, 82 to 120 ms, almost all
first-time font loading and fallback lookups). The worker now sends a large answer in parts of 128 Ki serialized
characters (22 messages at 1.5 MiB, 68 at 4.8 MiB), and the page lays out a hidden sample of the preview's text styles once
when idle.

| Measurement (single runs unless noted) | Before | After |
|---|---|---|
| 4x, slicedRender scenario, longest task | 119, 130 ms (180 ms traced) | 152 ms (218 ms traced) |
| 4x, worker answer task | 105 to 109 ms | under 50 ms |
| 4x, first frame's style and layout, first 4,000 characters (3 runs each) | 114 to 130 ms | 51 to 59 ms |
| 8x bursts of 600 ms, longest task | 344, 345 ms | 286 ms (354 ms with a smaller warm-up sample) |
| 8x bursts, worker answer task | 270 to 311 ms | 72 ms |
| Unthrottled rendered open 1 MiB / 2 MiB / 4.8 MiB | 1517 / 3083 / 8164 ms (earlier, best of 3) | 1464 / 2951 / 7991 ms |
| Split keystroke to preview, 100 KiB / 1 MiB / 2 MiB (median of 3) | 81 / 635 to 763 / 1194 to 1875 ms (earlier) | 75 / 541 / 1053 ms |

The longest task under bursts is now a batch frame; at 4x the last slice (forced layout for the scroll restore). Both are
still single tasks. `content-visibility: auto` on the blocks was tried and rejected (10 snapshot differences and one outline
navigation failure; ADR 0807 fourth addendum).

#### The last slice reads no layout; long frames named (folio-3h5 third pass, ADR 0807 fifth addendum)

Same machine, 2026-12-19, Edge, fake host, lightly loaded (CPU 10 to 15 % before each run). CI run 50427767038 logged a
1397 ms frame whose requestAnimationFrame callback spent 1333 ms in forced style and layout, then a 711 ms frame (701 ms
style and layout after one worker message; the 702 ms long task). Wrapping every animation-frame callback in the e2e
scenario (1x and 4x) found only Monaco's view rendering of the hidden editor (113 to 132 ms at 4x right after the mode
switch, 9 to 10 ms of it forced); the preview's own frame callbacks do not run during a first render. The last slice's
check for user scrolling read `scrollTop` (a forced layout of the whole slice) on every sliced render; it now runs only when
a saved position is restored.

| Measurement (single runs) | Before | After |
|---|---|---|
| 4x, slicedRender scenario, longest task | 152, 189 ms; last slice task 137 ms with 88 ms forced layout | 206 ms (batch frame, 185 ms style and layout); no forced layout in any long frame |
| 8x bursts of 600 ms, longest task | 286, 354 ms (fourth addendum) | 291, 317 ms |
| Unthrottled e2e spec, longest task | none of 50 ms or more | 0, 60 ms (two runs) |

No clear change in the longest task: the long tasks are batch frames whose layout the browser does anyway. The e2e log now
names each long frame's scripts (function, file and position), when they ran from the mode switch, and when the font
warm-up ran.

Monaco large-file mode (folio-3ep): Folio creates models with Monaco's defaults, so above 20 MB or 300,000 lines Monaco
stops tokenizing and above 50 MiB stops syncing the model to workers; nothing had to be tuned.

| Document | Open (doc.open to editor ready) | Key event, longest | Frame gaps while typing, p95 | Scroll frame gaps p95 / max | Ctrl+End then Ctrl+Home |
|---|---|---|---|---|---|
| 5 MB Markdown | 371 ms | 32 ms | 17 ms | 17 / 17 ms | 67 ms |
| 50 MB Markdown | 3761 ms | 32 ms | 17 ms | 17 / 33 ms | 66 ms |
| 50 MB CSV | 3399 ms | 48 ms | 17 ms | 17 / 50 ms | 67 ms |

Budgets: key event 50 ms, scroll p95 33 ms; both met. In the real app the 50 MB raw open takes 1.9 s end to end
(above). Why the Playwright open is slower was not investigated (the fake host's transfer is the likely difference).

## What was fixed

1. **Rendered Markdown was quadratic in blocks** (ADR 0802). One inert document for all block builds left every DOMPurify
   `NodeIterator` registered on it, and each adopted node walked all of them. A new inert document every 64 blocks:
   4.8 MiB went from 59.5 s to 7.5 s in Folio, 2 MiB from 23.8 s to 2.9 s in Edge.
2. **Host payloads kept 1.5 GB in the array pool** (ADR 0803). `JsonSerializer.Serialize` of a 50 MB string rented
   buffers up to 6x its size that `ArrayPool.Shared` kept. `PayloadJson` writes long strings itself into unpooled buffers:
   in-process `doc.open` of 50 MB allocates 688 MiB instead of 2,295 MiB and keeps 102 MiB instead of 1,638 MiB after a GC;
   Folio's private bytes with one 50 MB file went from 2.4 to 1.0 GiB.
3. **Large HTML opened Rendered** (ADR 0804): a 56 MiB page took 21.5 s and about 4 GB in WebView2. HTML above the preview
   limit now opens raw like Markdown and CSV (1.9 to 2.2 s).

The preview threshold stays 5 MiB (ADR 0802) and the large-file notice is unchanged.

### Host receive path (folio-8gx.10, ADR 0806)

In-process, no WebView2: `tests/Folio.Core.Tests/Bridge/BridgeReceiveMemoryTests` feeds a `doc.getText` response through the
real `BridgeEndpoint` as the page's carrier plus `transfer.chunk` frames (131,072 characters each). The text is 52,000,000
characters with astral pairs, NUL, C0 controls, CR, LF, CRLF, quotes, backslashes, BOM and U+2028; the payload JSON is
72,000,026 characters. "Allocated" is `GC.GetTotalAllocatedBytes(precise: true)` across feeding the frames and awaiting the
result (the endpoint's loop runs on thread-pool threads, so the per-thread counter would miss it); "retained" is
`GC.GetTotalMemory(forceFullCollection: true)` after minus before, less the result string (99 MiB), with the frames alive
both times. Same machine as above, Debug build of the test project, 2026-12-12, three runs each (identical to within 2 MiB):

| | Before | After |
|---|---|---|
| Allocated while receiving | 1,090 MiB | 474 MiB |
| Left on the heap after a full GC (pooled arrays) | 260 MiB | 4 to 6 MiB |

Rerun: `FOLIO_MEASURE_OUT=<file> dotnet test --project tests/Folio.Core.Tests -c Debug -- --filter-class "*BridgeReceiveMemoryTests"`
appends the numbers to the file. Not measured: the same receive inside Folio with a real WebView2 page (the frames then come
from `WebMessageAsJson`; the endpoint code is the same), and a Release build.

## Fewer cores (folio-fh3)

Same machine, `--cores 2 --warm-runs 1` (affinity 0x3 on Folio and every WebView2 process, `DOTNET_PROCESSOR_COUNT=2`):

| | 24 processors | 2 processors | Budget at 2 (ADR 0801: doubled) |
|---|---|---|---|
| Cold start: first window / first render | 980 / 1861 ms | 831 / 2225 ms | 5.0 s render |
| Warm start: first window / first render | 756 to 820 / 1486 to 1615 ms | 875 / 2275 ms (1 run) | 2.0 / 4.0 s |
| First editor, creation to render (new WebView) | 600 to 760 ms | 1228 to 1236 ms | |
| Open in new window: Markdown 4 KiB / 100 KiB | 629 / 795 ms | 923 / 1573 ms | 2.0 s |
| Markdown 1 MiB / 4.8 MiB rendered | 2185 / 7467 ms | 4614 / 11358 ms | 5 / 20 s |
| CSV 1 MiB / 4.8 MiB rendered | 672 / 938 ms | 1079 / 1519 ms | |
| HTML 5 KiB / 1.1 MiB rendered | 596 / 774 ms | 1240 / 2023 ms | |
| 50 MiB Markdown / CSV / HTML (raw) | 1901 / 1865 / 2226 ms | 2429 / 2224 / 2640 ms | 10 s |
| New tab, spare on: launch to rendered, median / max | 400 / 486 ms | 635 / 896 ms | 1.2 s median |
| New tab, spare off | 637 / 722 ms | 968 / 1448 ms | |
| Editor creation to render, spare on / off (median) | 256 / 499 ms | 480 / 820 ms | |
| Tab switch, median / max | 48 / 63 ms | 63 / 64 ms | 200 / 500 ms |
| Longest UI message, any phase | 102 ms | 121 ms | 250 ms |
| Memory: idle / 1 / 8 / 20 tabs | 146 / 600 / 1749 / 1953 MiB | 145 / 598 / 1863 / 2021 MiB | |
| Memory: one 50 MiB file (Folio process) | 1039 MiB | 1043 MiB | 1.5 GiB |

Every budget holds on two processors. The spare matters more with fewer cores: it saves about 240 ms per new tab on 24
processors and about 330 ms on 2 (median launch to rendered), so it stays on by default (folio-fh3). The memory thresholds
for disposing the spare (90 percent load or under 1 GiB free, ARCHITECTURE 4.5) were not changed: the spare's cost (one
idle renderer, about 60 MiB) is the same at any core count, and memory pressure could not be produced on a 94 GiB machine
without starving the owner's own programs, so the rule is covered only by `SpareEditorTests`, which inject the low-memory signal
(`SystemMemory.IsLow`'s real `GlobalMemoryStatusEx` reading was not exercised under pressure).

### What can and cannot be simulated

- **Simulated:** fewer logical processors for Folio and its WebView2 processes (affinity, inherited by the children and
  checked in the report), and .NET's view of the processor count (thread pool size, GC heap count).
- **Not simulated:** a slower clock or smaller caches (the pinned cores are still Zen 5 at full speed), slower memory, a
  slower or cold disk (inputs are in the file cache), a weaker or absent GPU (WebView2 composites on this GPU), less RAM
  (94 GiB here; the spare's memory-pressure rule, 90 percent load or under 1 GiB free, never fired), other programs
  competing for the two cores, and Windows' efficiency-core scheduling. Whether Chromium sizes its own thread pools from the
  affinity mask was not checked.
- **Not measured at all:** a real low-end PC, a cold boot (no WebView2 Runtime in the file cache), an installed (Velopack)
  build rather than `bin/Release`, high-DPI scaling cost, network drives, and files opened while an agent rewrites them
  (the change monitor's cost under heavy write load).

## Known issues and follow-ups

- ~~The first rendered patch of a multi-megabyte Markdown file is one main-thread task (3.4 s at 4.8 MiB).~~ Time-sliced
  (folio-8gx.8, ADR 0807): longest task 131 to 191 ms at 4.8 MiB, render-complete 15 to 30 percent later. A patch of an
  already shown document (an agent rewriting all of a large file) builds in slices but changes the DOM, and lays it out, in
  one step.
- Live split-view updates above about 1 MiB lag by the full parse (0.7 s per MiB); the 150 ms target is for typical
  documents.
- ~~The HTML view's 700 ms live reload (ADR 0402) has no size gate (folio-8gx.9).~~ Fixed by ADR 0805: above the preview limit
  automatic reloads pause with a notice; Reload or switching to the rendered view draws the current text (not re-measured
  end to end, the cost of one explicit load is the HTML row above).
- ~~Receiving large text from the page (`doc.getText`) still uses System.Text.Json's pooled buffers (ADR 0803, folio-8gx.10).~~
  Fixed by ADR 0806 (see "Host receive path" above).
- About 150 MiB per rendered tab in WebView2; bounded by the 8-editor cap, not reduced.
