# 0801. Performance budgets for v1 and how they are measured

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** folio-8gx.1, folio-3ep, folio-fh3 (M8 performance pass)

## Context

SPEC gives two numbers: the split-view preview updates "under 150 ms for typical documents" (5.2) and a 50 MB text file
opens "without freezing" (5.10), with live preview off above a threshold. It sets nothing for startup, opening, tab
switches, typing in a large file or memory. M8 has to say whether Folio is fast enough, so it needs numbers to hold the
measurements against. They are proposed here and are the owner's to change.

## Decision

**Budgets** (reference: the measuring machine, 24 logical processors, Release build; docs/PERFORMANCE.md has the
results). "Freeze" means Folio's UI thread (WPF; all windows share it) not processing window messages; it is measured
from outside with `WM_NULL` round trips.

| Area | Budget |
|---|---|
| Startup, warm: process start to first window | 1.0 s |
| Startup, warm: process start to first render of a small file given on the command line | 2.0 s (cold, new data folder: 2.5 s) |
| New tab in a running Folio (a second launch forwards a file of up to 100 KB), launch to rendered | 600 ms median |
| Open in a new window, up to 100 KB Markdown, rendered | 1.0 s |
| Rendered Markdown, 1 MiB, open to rendered | 2.5 s |
| Rendered Markdown up to the preview limit (5 MiB) | 10 s, with no freeze |
| 50 MB file (opens raw), open to rendered | 5 s |
| Freeze during any of the above | never over 250 ms (the limit `LargeDocumentTests` already asserts) |
| Switch to a tab whose editor is live | 100 ms median, 250 ms max |
| Typing in Monaco at 50 MB: Event Timing duration of key events | 50 ms max (three frames) |
| Scrolling in Monaco at 50 MB: frame gaps | p95 33 ms |
| Live preview, typical document (100 KiB) | 150 ms (SPEC 5.2) |
| Memory, idle with one empty window | 250 MiB total private |
| Memory, 1 rendered tab / 8 / 20 (live-editor cap 8) | 700 MiB / 2 GiB / 2.5 GiB total private (Folio plus its WebView2 processes) |
| Memory, Folio's own process with one 50 MB document open | 1.5 GiB private |

With fewer processors (`Folio.Perf --cores 2`), the time budgets are doubled; no budget is set for real slow hardware
until the owner measures one.

**Measurement.** `tools/Folio.Perf` (launches Release Folio.exe in automation mode, no activation, temporary data
folders, generated inputs; numbers from Folio's own log lines and the automation channel's render-complete wait, no fixed
sleeps apart from a stated 1.5 s "think time" between new tabs so the spare can be prepared) and
`pnpm --dir src/Folio.Web run test:perf` (Edge, the WebView2 engine, against the fake host: rendered open time by size,
split-view update latency, Monaco at 5 and 50 MB). Neither runs in `ci` or the milestone gate: they are slow and their
numbers depend on the machine. Assertions in the perf specs are an order of magnitude above the measurements and only
catch regressions such as the quadratic render of ADR 0802.

## Consequences

- Every budget is met on the measuring machine after the M8 fixes (ADR 0802, 0803, 0804), on 24 processors and pinned to
  2. Before them, four were missed: rendered Markdown at 1 MiB (2.9 s) and 4.8 MiB (59.5 s), the 56 MiB HTML page (21.5 s, opened
  rendered) and Folio's memory with one 50 MB file (2.4 GiB). The numbers are in docs/PERFORMANCE.md.
- Memory budgets are set at the measured level, not from a target: one rendered tab costs about 150 MB in its WebView2
  renderer; the live-editor cap (8, ADR 0130) is what bounds it. Lowering it further would need fewer renderers per tab
  set (one page for several tabs, which ADR 0018 decided against) or hibernation.
- A slow or 2-core physical machine was not measured; `--cores 2` pins processors but keeps this machine's clock, caches,
  memory and disk (docs/PERFORMANCE.md, "What cannot be simulated").
