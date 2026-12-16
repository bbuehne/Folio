# 0831. The UI latency probe keeps a foreground sample in flight at all times

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16

## Context

`UiLatencyProbe` (ADR 0092 as amended by folio-72m.23, ADR 0134) asserts the longest wait of a Win32 message posted
to the UI thread ("foreground"), and logs the wait of an `Input`-priority dispatcher operation queued when such a
message arrives ("Input priority"). One probe thread alternated the two: post a foreground message and wait for it,
then post an Input-priority message and wait until its operation ran, then start again.

An Input-priority operation runs only when no posted message or input is pending; otherwise WPF defers it to a 1 ms
`WM_TIMER` delivered once the posted queue is empty (ADR 0092). During busy periods the probe therefore spent most of
its time waiting on Input-priority samples, and in that time no foreground message was posted. A UI-thread stall that
began while an Input-priority sample was pending was recorded only in the logged Input-priority maximum, never in the
asserted foreground maximum. `UiStallSampler` watches the pending foreground sample, so it captured no stack for such
a stall either.

folio-00c found this in `FindInFilesPanelTests`: a 320 to 370 ms stall fell on the Input-priority sample in 10 of 10
local runs, the asserted foreground maximum stayed near 10 ms, and the test passed while the UI thread was blocked
(folio-8t9). `UiThreadMonitor`'s "longest gap after a posted message" saw it every time.

## Decision

- The two kinds of sample run on **separate probe threads**, each with its own handshake event and its own fields for
  the UI thread's start time and CPU. The foreground thread posts, waits, sleeps ~1 ms and posts again regardless of
  any Input-priority sample, so a foreground message is always queued or being handled. A stall of the UI thread of
  more than a few milliseconds is therefore always inside some foreground sample's wait.
- The asserted quantity is unchanged in meaning (wait of a message posted to the UI thread, timed on the UI thread),
  and so are the limits (250 ms in `LargeDocumentTests`, `FindInFilesPanelTests`, `WebViewThreadTests`). Only the
  coverage changes: the assertion can no longer miss a stall that overlaps an Input-priority sample.
- The Input-priority sample stays diagnostic only, for the reasons in ADR 0092 (it also counts time the thread was busy
  with a steady stream of short posted messages, which is not "blocked").
- Neither thread calls into the dispatcher (ADR 0134); both use `PostMessage` to the probe's own message-only window.

Alternatives considered:

- **Assert `UiThreadMonitor`'s longest gap after a posted message.** A gap includes idle waits when nothing is
  queued, so it is not "blocked" unless something keeps the queue busy. With a continuous foreground sample it is
  bounded by the foreground wait anyway; it stays in the log for attribution.
- **Assert both sample kinds.** Re-introduces the false failures ADR 0092 removed (Input-priority waits of 260 to
  870 ms while the UI thread handled short messages).

## Measurements

Local, Debug, 24 logical processors, no other test load, 2026-12-16:

- `LargeDocumentTests`, 10 consecutive runs, 3 of 3 tests passed in each. Longest foreground wait per window over the
  10 runs: new tab 50 MB 7.1 to 36.5 ms; new tab 5 characters 1.7 to 21.1 ms; `doc.open` 50 MB 1.3 to 6.0 ms;
  `doc.getText` 50 MB 1.3 to 5.6 ms. The Input-priority maximum in the same windows was 20 to 121 ms (logged only). No
  foreground sample was overdue by more than 40 ms, so no stall stack was recorded.
- Full `Folio.App.Wpf.Tests` (500 tests): `FindInFilesPanelTests` 10 000 matches showed a foreground maximum of 73.2 ms
  (Input priority 92.9 ms) at +56 ms, with the stall sampler attributing it: UI thread Running, inside
  `MediaContext.RenderMessageHandler` (first render/layout of the results), ~63 ms of UI CPU, plus an 11 ms gen0 GC. It is
  under the 250 ms limit. Here both kinds saw it; no same-run comparison with the old probe was made, so this run does
  not by itself show the old probe missing it (folio-00c's 10 of 10 runs did, before its row-realization fix).

These runs are on an unloaded fast machine. CI (2 to 4 cores) and a loaded machine were not run with this change.

## Consequences

- Twice as many probe messages reach the UI thread while a window is measured (still one in flight per kind,
  ~1 ms apart). In the runs below this did not change end-to-end times measurably.
- `UiStallSampler` now records stacks for every overdue stall, not only for those that fell on a foreground sample.
- Earlier passing results that relied on the gap are not re-validated by this ADR beyond the runs listed here.

## References

- SPEC 5.10; ADR 0092, 0134; Beads folio-8t9, folio-00c, folio-63y.
- `tests/Folio.App.Wpf.Tests/Infrastructure/UiLatencyProbe.cs`, `UiResponsiveness.cs`, `UiStallSampler.cs`.
