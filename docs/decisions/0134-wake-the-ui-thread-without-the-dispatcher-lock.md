# 0134. Wake the UI thread without the dispatcher lock: transport posts and the latency probe

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

CI run 48441506590 (windows-latest, 2 logical processors) failed
`LargeDocumentTests.New_tab_creation_and_first_doc_open(large: True)` (folio-72m.29). The log showed:

- a Send-priority UI delay of 284.4 ms at +2480 ms, with 0 ms of UI-thread CPU inside it;
- a longest dispatcher operation of 17.5 ms;
- a 372.9 ms gap after the dispatcher's own posted message (0xC139, HwndWrapper);
- a 55 ms background-GC suspension at +2517, during `doc.open` (8.7 s of the 10.6 s total).

So the UI thread was not running managed work, and no dispatcher operation was running. The limit
(250 ms, ADR 0092) stays.

To find out what such a thread does, the test diagnostics gained `UiStallSampler`. While a probe
sample is overdue by more than 40 ms, it records:

- the UI thread's kernel state and raw wait reason (`NtQuerySystemInformation`);
- the threads of the process tree that are running or ready;
- the UI thread's exact CPU cycles;
- its call stack (`NativeStack`: suspend, `RtlVirtualUnwind`, module+offset). JIT-compiled frames are
  named only when `FOLIO_TEST_JIT_NAMES=1` is set.
- the stacks of the other threads in the process, when the UI thread is waiting for a lock.

It was reproduced locally (Debug) by pinning the test process to 2 cores (`start /affinity 3`, which
the WebView2 processes inherit) with one CPU-bound process on the same cores.

## Findings

With the code as it was (the transport and the probe from ADR 0092), 11 runs on 2 cores with 1 busy
process:

- `doc.getText` had a foreground wait over 250 ms in 6 of the 11 runs (262 to 1157 ms).
- The UI thread was in `Waiting/UserRequest` with almost no CPU. Its stack was
  `Dispatcher.ProcessQueue → Monitor.Enter_Slowpath → CoWaitForMultipleHandles`: it was waiting for
  the dispatcher's internal lock right after retrieving the dispatcher's posted message, before any
  operation started. This matches the CI signature: a long gap after 0xC139, no long operation, no CPU.
- The lock holder, captured in the same stall, was the latency probe's own thread, in state
  `Ready` (preempted), at
  `UiLatencyProbe.Run → Dispatcher.Invoke → InvokeAsyncImpl → RequestForegroundProcessing → PostMessage`.

WPF's `InvokeAsync` from another thread enqueues and calls `PostMessage` while holding the
dispatcher lock. `PostMessage` readies the UI thread (with the GUI wake boost). On a saturated
machine the caller is then preempted while it still holds the lock, and the UI thread blocks on
that lock in its next `ProcessQueue` until the caller is scheduled again.

`WebViewBridgeTransport` did the same from thread-pool threads for every host-to-page message: about
420 cross-thread `InvokeAsync` calls for a 50 MB `doc.open`. In the CI window both the probe and the
transport were posting.

Not the cause:

- GC: no long pauses locally.
- `PostWebMessageAsJson`: each post is one dispatcher operation, and the longest was 23 ms.

Other waits seen (not fixed here):

- `Ready`: the UI thread itself was descheduled by the busy process.
- `WrResource`: the window manager's global lock, inside `GetMessage`, in WebView2 controller
  creation (folio-6oh), and in the test monitor's own `GetClassName` call (now cached).
- On this machine only, one 285 ms wait inside a `WM_GETOBJECT` sent by a UI Automation client
  (`UIAutomationCore` under `PresentationCore`). CI runs the FlaUI project separately, after this one.

## Decision

1. **Transport (product).** `WebViewBridgeTransport.SendAsync` no longer calls `Dispatcher.InvokeAsync`.
   - It enqueues the message in a `ConcurrentQueue` and wakes the UI thread with a Win32 `PostMessage`
     to a message-only `HwndSource` that the transport owns. The window lives as long as the
     `EditorWebView`.
   - The UI thread posts one queued message per wake, so the old interleaving with input and
     rendering is kept. Order stays FIFO.
   - The sender's task completes on the thread pool (`RunContinuationsAsynchronously`). Post
     exceptions and cancellation reach the sender as before.
   - If the window is gone, it falls back to `BeginInvoke`. If the dispatcher has shut down, queued
     messages fail with `BridgeException(Cancelled)`.
   - The `IBridgeTransport` contract and Core are unchanged.
2. **Probe (measurement).** `UiLatencyProbe` posts a Win32 message to its own message-only window
   and times the UI thread's handling of it. It never calls into the dispatcher from its thread,
   because the old probe was caught causing the stall it measured.
   - The asserted quantity is the wait of a message posted to the UI thread. It queues behind the
     running handler and every message already posted, as a keystroke does. This is at least as strict
     as the old Send-priority operation, which could start at an earlier, already-posted
     `ProcessQueue` message.
   - The Input-priority sample is now queued from the UI thread when the message arrives. It stays
     diagnostic only.
   - The limit is unchanged at 250 ms.

## Measurements (local, Debug, longest foreground wait per run)

All rows below are 2 cores with 1 busy process:

| Variant | runs | `doc.open` 50 MB | `doc.getText` 50 MB | new tab, 50 MB | new tab, 5 chars |
|---|---|---|---|---|---|
| Before (old transport, old probe) | 11 | median 26, max 117 ms | median 317, max 1157 ms | median 30, max 285 ms | median 86, max 115 ms |
| Old transport, new probe | 3 | max 8 ms | max 96 ms | max 70 ms | max 68 ms |
| After (new transport, new probe) | 3 | max 98 ms | max 240 ms (`Ready`: descheduled) | max 101 ms | max 201 ms (WebView2 creation, folio-6oh) |

End to end, on 2 cores with 1 busy process:

| | Before, median (11 runs) | After, median (3 runs) |
|---|---|---|
| `doc.open` 50 MB | 3.6 s | 3.8 s |
| `doc.getText` 50 MB | 2.9 s | 2.9 s |
| New tab, 50 MB | 5.3 s | 5.8 s |

These are within the run-to-run spread seen (3.4 to 4.5 s for `doc.open` before), but there are
only 3 runs after.

Limits of this evidence:

- The lock-holder stacks caught the **probe** thread, not the transport. In the 3 runs of "old
  transport, new probe" no lock wait occurred. The transport change rests on the same mechanism (a
  cross-thread `InvokeAsync` 420 times per transfer), not on a captured transport-held stall.
- The "after" runs were taken before the monitor's `GetClassName` cache.
- No run after the change was made on 2 cores without load, or unconstrained, and CI was not run.
  The window-creating tests were stopped at the owner's request.

## Consequences

- A host-to-page transfer no longer gives a thread-pool thread the dispatcher lock in a hot loop.
  Other cross-thread `Dispatcher.InvokeAsync`/`BeginInvoke` callers in the shell
  (`AutomationHost`, `PrimaryShell`, `WpfUiDispatcher`, `BridgeSession`) still can cause the same
  inversion, but they are occasional, not per message.
- `WebViewBridgeTransportTests` check FIFO order on the UI thread, that no dispatcher operation is
  posted from the sending thread, that continuations run off the UI thread, and that failure,
  cancellation and dispose behave as described.
- CPU starvation itself (`Ready`) and window-manager lock waits (`WrResource`) can still exceed
  250 ms on a slow, loaded runner. If CI fails again, the log now says which. WebView2 creation
  waits remain folio-6oh.

## References

- SPEC 5.10; ADR 0045, 0092; Beads folio-72m.29, folio-72m.23, folio-6oh.
- `src/Folio.App.Wpf/WebHost/WebViewBridgeTransport.cs`;
  `tests/Folio.App.Wpf.Tests/Infrastructure/UiLatencyProbe.cs`, `UiStallSampler.cs`, `NativeStack.cs`,
  `JitMethodMap.cs`; `tests/Folio.App.Wpf.Tests/WebViewBridgeTransportTests.cs`.
