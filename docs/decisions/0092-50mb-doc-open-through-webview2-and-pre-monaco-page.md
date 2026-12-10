# 0092. 50 MB doc.open through real WebView2 meets "no freeze" with chunking; pre-Monaco page host

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0045 owed the end-to-end 50 MB measurement through WebView2's own IPC to folio-7aq.2 and said
to adopt `PostSharedBufferToScript` if chunking misses SPEC 5.10's "open a 50 MB text file
without freezing". The page had no bridge wiring yet (Monaco is folio-7aq.3), and the page build
id is not stamped by any build step yet.

Measured by `LargeDocumentTests` (Debug build, dev machine, 50 000 000 UTF-16 units with CRLF,
non-ASCII and emoji; UI wait = longest delay of an `Input`-priority dispatcher operation queued
every ~1 ms from another thread):

| Path | End to end | Longest UI wait | Mean UI wait |
|---|---|---|---|
| `doc.open` host -> page (chunked, ADR 0045) | 2.0 to 2.6 s | 9 to 32 ms | 1.2 to 2.1 ms |
| `doc.getText` page -> host | 1.5 to 1.8 s | 17 to 73 ms | 1.0 to 3.1 ms |
| New tab: WebView2 creation + page load + hello + `doc.open` of 50 MB | 2.0 to 2.9 s | 47 to 66 ms | 2.4 to 3.4 ms |
| New tab with a 5-character document | 0.36 to 0.57 s | 53 to 73 ms | 7 to 11 ms |

The new-tab rows exclude showing the test window (170 to 400 ms synchronous, a WPF/shell cost).

## Decision

- Keep chunked transfers (ADR 0045); do not adopt shared buffers. The UI thread never waits on the
  transfer: serialization and chunking run on a thread-pool thread, and each post is one short
  dispatcher operation.
- The tests assert a longest UI wait under 250 ms: a clearly felt hitch but far from a freeze,
  with headroom for CI and GC pauses. The measured numbers above are the baseline to compare.
- Until Monaco lands, the page keeps the latest `doc.open` as a plain string
  (`src/Folio.Web/src/host/pageHost.ts`) and answers `doc.getText` and `doc.flush` from it, so the
  host path is testable end to end. folio-7aq.3 replaces `PlainTextDocument` with the Monaco model.
- Build id: page `dev` (`src/buildInfo.ts`), host `EditorWebViewOptions.BuildId` default `dev`. A
  mismatch is only a warning (ADR 0048). Stamping a real id into both belongs with packaging.

## Consequences

- 2 s for 50 MB is the transfer alone; Monaco's own model creation and tokenization for 50 MB are
  not measured here (folio-7aq.3 and M8 must measure the page side with Monaco).
- The 250 ms bound would catch a regression to synchronous work on the UI thread.

## Alternatives considered

- **PostSharedBufferToScript now:** more code (buffer lifetime, no page-to-host equivalent) for a
  problem the measurements do not show.
- **A 100 ms assertion bound:** the dev machine already showed 73 ms; it would be flaky on CI.

## Amendment 2026-12-09: what the UI-wait measurement measures (folio-72m.23)

CI (windows-latest, Release) failed `New_tab_creation_and_first_doc_open(large: True)` with a
266.1 ms "UI max wait" (limit 250 ms). The investigation added UI-thread-side attribution to the
tests: per-sample queue delay timed on the UI thread (not only the probe's round trip),
`Dispatcher.Hooks` operation durations, gaps between Win32 messages the UI thread's pump retrieves,
the UI thread's own CPU time (`GetThreadTimes`) during the longest delay, and GC pauses
(`GC.GetTotalPauseDuration` plus runtime GC events). All of it is written to the test output.

Findings (Release; local machine pinned to 2 cores with process affinity, which WebView2's
processes inherit):

- **Not probe-thread starvation.** The queue delay timed on the UI thread equals the round trip
  to within ~1 ms in every run, so hypothesis (a) of the bug is ruled out.
- **Not GC.** 0 to 2 GC pauses per window, longest 2.8 ms.
- **Not one long operation of ours.** Serialization and chunking run on the thread pool
  (confirmed: the handshake continuation and `doc.open` run off the UI thread). Each
  `PostWebMessageAsJson` of a 128 Ki-char frame takes p50 1.5 ms, max 5.9 ms on 2 cores (723
  posts, about 1.1 s of UI-thread time for 50 MB, interleaved with everything else).
- **The old probe measured something stricter than "blocked".** It queued at
  `DispatcherPriority.Input`, which WPF puts in its *background* range: `Dispatcher.ProcessQueue`
  runs such an operation only when `IsInputPending()` is false. That check is
  `MsgWaitForMultipleObjectsEx(..., 0x200F, MWMO_INPUTAVAILABLE)`, and the mask includes
  `QS_POSTMESSAGE`. Otherwise WPF defers it to a 1 ms `WM_TIMER`, which Windows delivers only
  once the posted queue is empty, with 10 to 15.6 ms granularity. During a transfer, WebView2's
  `Chrome_MessageWindow` tasks and the dispatcher's own posted `DispatcherProcessQueue` messages
  keep the posted queue busy. The Input-priority wait therefore grows to 100 to 270 ms on 2 cores
  while the UI thread keeps processing messages, each one short. One local run on 24 cores also
  hit 270 ms during `doc.getText` this way.
- **WebView2 controller creation is a real but smaller stall.** Inside `EnsureCoreWebView2Async`
  the UI thread is sometimes unavailable for 40 to 200 ms. The UI thread uses almost no CPU in
  that window: it waits inside the runtime (the longest gaps follow WebView2's own
  `Chrome_MessageWindow` message). This happens equally with a 5-character document, and it is
  the browser cold start of a fresh user-data folder.

Decision:

- The tests assert the wait of a **foreground (`Send`-priority) operation queued from another
  thread**, timed on the UI thread. It queues behind the running handler and the posted messages
  already queued, as a keystroke or click does. That is "the UI thread was blocked for X ms", the
  quantity SPEC 5.10's "no freeze" is about. The limit stays **250 ms**.
- The Input-priority wait stays in the log beside it, with the operation monitor, message gaps,
  UI CPU and GC pauses, so a future failure on CI is attributed from the log alone.
- No GC configuration change: GC pauses are not a factor.

Measured after the change, with Monaco in the page (Release, affinity 2 cores, 12 consecutive
runs of `LargeDocumentTests`, all 3 tests passing in all 12). Longest wait per run:

| Window | Foreground (asserted), median | Foreground, range | Input-priority (logged), range | End to end |
|---|---|---|---|---|
| `doc.open` 50 MB host -> page | 6 ms | 2.8 to 55 ms | 3.5 to 82 ms | 3.1 to 3.4 s |
| `doc.getText` 50 MB page -> host | 6 ms | 1.9 to 180 ms | 6.9 to 367 ms | 2.1 to 2.4 s |
| New tab, 5 characters | 25 ms | 15 to 78 ms | 15 to 100 ms | 0.9 to 1.1 s |
| New tab, 50 MB | 30 ms | 8.5 to 52 ms | 15 to 196 ms | 2.8 to 3.4 s |

With the old Input-priority assertion, 3 of these 12 runs would have failed (`doc.getText`:
324, 367 and 261 ms), while the foreground maximum in those same windows was 13, 9 and 7 ms.
Before the change, an earlier 2-core series failed 1 of 6 runs (258 ms, `doc.open`).

Pinned to a single core (4 runs, all passing): the foreground maximum was 66 to 69 ms in
`doc.open`, 5 to 69 ms in `doc.getText` and 17 to 197 ms in new tabs (the 197 ms during WebView2
creation). In the same windows the Input-priority wait reached 873 ms (`doc.getText`) and 414 ms
(new tab, 5 characters). After Monaco landed, CI reported "UI thread blocked 470 ms during
doc.open" with the old Input-priority probe, which logged no attribution. That number fits this
pattern: page-side work (Monaco) keeps WebView2's posted messages flowing longer. This is
inferred, not proven for that CI run; the new log lines will show it directly on the next one.

Consequences and limits:

- WebView2 creation stalls belong to the runtime's cold start, not to Folio's bridge or transfer
  code: the UI thread waits (near-zero CPU) in the synchronous part of environment creation and
  in `EnsureCoreWebView2Async`. Each test uses a fresh user-data folder, so every test pays a
  browser cold start. Usually 20 to 200 ms on 2 cores, but one run on a machine loaded by other
  work reached 705 ms at +1 ms, with window `Show()` 918 ms and `InitializeAsync` 19.5 s in the
  same run. The new-tab tests can therefore still fail intermittently on a slow or loaded CI
  machine, with a document of any size. The log then shows "at +N ms" before `doc.open` with
  near-zero UI CPU. `AppWebEnvironment.PrewarmWhenIdle` already moves environment creation off the
  first tab's path in the app, but it still runs on the UI thread, so it moves this wait rather
  than removing it. Removing it (for example, creating the environment and controllers on a
  dedicated WebView2 UI thread) is a separate design question, not part of this fix.
- A busy UI thread still delays `Input`/`Background`-priority WPF work by up to ~270 ms during a
  50 MB transfer on a slow machine (deferred until the posted queue drains). The foreground wait,
  which a hardware input message also has to clear, stays lower (table above); this is inferred
  from the probe, not measured with real input. Shell code must not rely on Background-priority
  work running promptly during a large transfer.

## Amendment 2026-12-10: the probe and the transport took the dispatcher lock (folio-72m.29)

The CI failure at 284 ms was a priority inversion on WPF's dispatcher lock, and the probe itself was caught holding that lock. ADR 0134 records the evidence, the posted-message probe that replaces the cross-thread Send-priority operation (the limit stays 250 ms), and the transport change.

## Amendment 2026-12-09 (folio-6oh): WebView2 creation waits are off the UI thread

The "separate design question" above was taken up in ADR 0135. The environment and the controllers now run on a dedicated WebView2 thread. The bridge transport runs there too. The UI thread runs at `AboveNormal` priority. The CI wait of 541.7 ms was a synchronous cross-process `SetWindowPos` inside `EmbeddedBrowserWebView.dll`, waiting for a starved browser process. It no longer lands on the UI thread: `WebViewThreadTests` freezes the browser process, and the UI wait drops from 1148 ms to 61 ms. The 250 ms bound is unchanged.
## References

- SPEC 5.10; ARCHITECTURE 4.5, 6.5, 7; ADR 0045, 0048, 0090.
- Beads folio-7aq.2, folio-7aq.3.
- `tests/Folio.App.Wpf.Tests/LargeDocumentTests.cs`, `Infrastructure/UiLatencyProbe.cs`.
