# 0135. WebView2 controllers on a dedicated thread; the UI thread above normal priority

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

CI run 48452140223 (windows-latest, 2 logical processors) failed
`LargeDocumentTests.New_tab_creation_and_first_doc_open` with a 541.7 ms foreground UI wait (limit 250 ms,
ADR 0092/0134) (folio-6oh). The stall sampler showed:

- the UI thread in `Waiting/WrUserRequest`, about 3 ms of CPU across the stall;
- the last retrieved message was 0x0401 on a `Chrome_MessageWindow`;
- the stack: `win32u` < `USER32` < `EmbeddedBrowserWebView.dll` (several frames) < the `Chrome_MessageWindow`
  window procedure < `CallWindowProcW` < the WPF dispatcher loop.

## Findings

**What the wait is.** WebView2's client library (`EmbeddedBrowserWebView.dll`, loaded in our process) runs
Chromium tasks on the thread that owns the controller. It schedules them by posting 0x0401 (`WM_USER + 1`)
to its `Chrome_MessageWindow`. Some of these tasks call `SetWindowPos` and `ShowWindow` on windows owned
by the **browser process** (`msedgewebview2.exe`). Win32 delivers the resulting messages to the owning thread
synchronously, so the caller waits in `WrUserRequest` until the browser process's thread runs. On a
CPU-starved machine that thread may not run for hundreds of milliseconds.

Evidence (local, Debug, symbols not resolved: module + offset only, no PDBs downloaded). The browser process
of the test was frozen with `NtSuspendProcess` in a duty cycle (a deterministic stand-in for a starved
browser process). UI-thread stacks during the stalls:

| When | Native frame under `EmbeddedBrowserWebView.dll` | Called from |
|---|---|---|
| controller creation (`EnsureCoreWebView2Async`) | `NtUserSetWindowPos` | a 0x0401 task |
| right after creation (first show) | `NtUserShowWindow` | a 0x0401 task |
| tab shown/hidden (`IsVisible` change) | `NtUserShowWindow` | `CoreWebView2Controller.set_IsVisible` < `WebView2Base.UIElement_IsVisibleChanged` |
| dispose | `NtUserShowWindow` | `set_IsVisible(false)` during `Dispose` |

The CI stack has the same shape (`win32u` < `USER32` < EBWV task < `Chrome_MessageWindow` procedure); the
offsets differ because CI runs a different runtime build. Moving or resizing the window did not stall.

The WebView2 threading-model documentation says: "The WebView2 must be created on a UI thread that uses a
message pump. All callbacks occur on that thread, and requests into the WebView2 must be done on that thread."
It does not require that thread to be the thread owning the parent window. Running the controller on
another thread therefore moves these synchronous calls off the UI thread.

**A second cause appeared after the first fix.** With the controllers moved, one of five constrained runs
still failed at 334 ms. That stall was different: the UI thread was **Ready** (runnable, not waiting) for
the whole stall, with 1 ms of CPU, behind msedgewebview2 renderer threads at the same priority (p8;
`Ready` x78 in 5 snapshots). The test window is not the foreground window, so it gets no foreground boost.
The browser's own threads already run at p9-p12. This is plain CPU scheduling, not a wait on another process.

## Decision

1. **A dedicated WebView2 thread** (`WebViewThread`): an STA thread running its own WPF `Dispatcher`. It owns
   the `CoreWebView2Environment` (`AppWebEnvironment`) and every `CoreWebView2Controller`. One per
   `AppWebEnvironment`, so one per process in the app.
2. **`EditorWebView` hosts a plain child window, not the WPF `WebView2` control.** `WebViewHostWindow` is
   an `HwndHost` that creates a `Static` `WS_CHILD | WS_CLIPCHILDREN` window on the UI thread. The controller
   is created on the WebView2 thread with that window as `ParentWindow`. The UI thread forwards only what
   the WPF control used to forward, all as posts (never waits):
   - size (`WM_SIZE` of the host window) to `Controller.Bounds`;
   - visibility (`IsVisibleChanged`) to `Controller.IsVisible`;
   - top-level moves to `NotifyParentWindowPositionChanged`;
   - keyboard focus entering the host to `MoveFocus(Programmatic)` (and, since ADR 0136, `WM_SETFOCUS` on the host
     window);
   - `MoveFocusRequested` (Tab out of the page) back to WPF focus traversal.
3. **Posts to the WebView2 thread use `PostMessage` to a message-only window**, with a lock-free queue,
   never `Dispatcher.BeginInvoke` from the UI thread. ADR 0134: a cross-thread `BeginInvoke` takes the
   target dispatcher's lock, which the WebView2 thread may hold while it is preempted.
4. **The bridge transport runs on the WebView2 thread** (its message-only wake window is created there by
   `WebViewBridgeTransport.Start`). Page messages no longer pass through the UI thread at all.
5. **Everything that touches a `CoreWebView2` runs on the WebView2 thread.** The public surface of
   `EditorWebView` is now thread-agnostic: `InvokeAsync(Func<CoreWebView2, T>)`, `CapturePngAsync`,
   `IsSuspendedAsync`, `HasWebView`. The `CoreWebView2` and `IsSuspended` properties are gone, so wrong-thread
   use does not compile. `Activity` is raised on the WebView2 thread.
6. **Teardown does not destroy the browser's child window from the UI thread.** `DisposeAsync` closes the
   controller on the WebView2 thread, then waits (polling, up to 2 s) until the host window has no child
   before destroying it. Destroying a parent with a live cross-process child would send synchronous
   messages to the browser process again.
7. **The UI thread runs at `ThreadPriority.AboveNormal`** (`UiThreadPriority`, set in `PrimaryShell` before
   the `Application` is created). The WebView2 thread gets the same priority, because it took over the bridge
   work the UI thread did. The test UI thread (`WpfUiThread`) uses the same constant, so the tests measure
   the app's configuration. Both threads mostly wait for messages, so they take little CPU from the page.

## Options evaluated

- **Spare-only creation** (create every WebView ahead of time, ADR 0018): moves the creation wait to idle time
  but does not remove it. The `IsVisible` waits on every tab switch and on dispose stay on the UI thread.
  Rejected.
- **`CoreWebView2ControllerOptions`** (SDK 1.0.4370.26): profile, script locale, InPrivate, default
  background. Nothing changes the window calls. Rejected.
- **`CoreWebView2CompositionController`** (visual hosting, `WebView2CompositionControl` in WPF): the
  browser renders into a composition visual, so no cross-process child `HWND` is shown. But the host must
  forward mouse, keyboard, focus and UIA itself, and the WPF composition control renders by
  capture. That cost lands on typing latency, which is the editor's main job. Not tried; rejected on cost.
- **Disabling UIA for the WebView**: the stalls were not in UIA. Not applicable.
- **Dedicated thread** (chosen). Prototype first (since deleted), then the implementation, both measured
  below.
- **UI thread priority alone** (without the thread): does not help the `WrUserRequest` wait. The UI thread is
  not runnable then; it waits for the browser process.

## Measurements

Local, Debug, one machine (24 logical processors), with the measured run limited to two of them. All values are the longest foreground (posted-message) UI wait per run (`UiResponsiveness`, ADR 0134). The limit is 250 ms.

**Deterministic: browser process frozen** (`BrowserFreezer`, `WebViewThreadTests`). The scenario is a new tab, hide/show twice, a resize, then close.

| Code | Freeze | Longest UI wait | Stack in the longest stall |
|---|---|---|---|
| prototype, controller on the UI thread | 1000 of every ~1030 ms | 1011 ms | `NtUserSetWindowPos` in EBWV (CI signature) |
| prototype, controller on its own thread | 1000 of every ~1030 ms | 44 ms | none over 40 ms |
| before (HEAD) | 600 of every 640 ms | 230 ms (passes) | |
| before (HEAD) | 1500 of every 1550 ms | **1148 ms (fails)** | `NtUserShowWindow` < EBWV < `set_IsVisible` |
| after | 1500 of every 1550 ms | **61 ms** | the UI thread idle in `GetMessage` |
| after, 5 runs, 2 cores + 1 burner | 600 of every 640 ms | 41, 49, 80, 93, 54 ms | |

The test uses the 1500 ms freeze, because with 600 ms the old code still passed (230 ms).

**`LargeDocumentTests.New_tab_creation_and_first_doc_open`**: 2 cores (`start /affinity 3`) plus one hidden CPU-bound pwsh pinned to the same cores. Five runs per row.

| Code | 5 characters | 50 MB | Failures |
|---|---|---|---|
| before (HEAD) | 52, 50, 59, 48, 55 ms | 20, 33, 50, 34, 26 ms | 0/10 |
| before (HEAD), **4** burners, 1 run | 275 ms (`Ready` x5, `WrUserRequest` x1) | 104 ms | 1/2 |
| thread only | 18, **334**, 45, 16, 18 ms | 40, 6, 80, 3, 17 ms | 1/10 (UI thread `Ready` 334 ms) |
| thread + `AboveNormal` (final) | 16, 9, 10, 9, 60 ms | 14, 30, 8, 8, 9 ms | 0/10 |

The final runs also ran all `SpareEditorTests` and the frozen-browser test, and all passed (9 of 9 tests, 5 runs). Median for 5 characters: 52 ms before, 10 ms after.

Local starvation is milder than CI's. The old code passed every 1-burner run, so the 541 ms CI wait was **not** reproduced by CPU load alone. It was reproduced only with the frozen browser process.

## Consequences

- No UI-thread code may touch a `CoreWebView2`, its controller or the environment directly. Tests do the same
  through `EditorWebView.InvokeAsync` and `AppWebEnvironment.InvokeAsync`.
- The WPF `Microsoft.Web.WebView2.Wpf.WebView2` control is no longer used by the product.
  `RecoveryTests` now checks that a recreated controller reuses the same host window.
- `AppWebEnvironment` is `IDisposable` (it stops the thread). The shell does not dispose it: it is a
  background thread and ends with the process. Tests dispose it per test.
- `AcceleratorKeyPressed` keys were re-raised as WPF input by the WPF control. That path is gone. The
  editor's shortcuts reach the host through the bridge (ADR 0123), which did not depend on it. **Amended
  2026-12-10 (folio-72m.36, ADR 0136):** losing it broke Alt menu access keys from the editor. The WPF control's
  `WM_SETFOCUS` handling (focus restored onto the host window) was also not carried over, and nothing returned
  the keyboard to the editor after the palette closed. ADR 0136 adds both on this thread design:
  - `AcceleratorKeyPressed` is routed on the WebView2 thread by a pure function, and the shell's action is posted
    to the UI thread (Alt+access key, lone Alt, F10);
  - `WM_SETFOCUS` on the host window posts `MoveFocus`;
  - `EditorKeyboard` gives the active editor the focus back on reactivation and after the menu bar.
  - `MoveFocusRequested` now posts to the UI thread through `UiThreadMailbox` instead of `Dispatcher.BeginInvoke`.
- A tab could now be moved between windows by changing `Controller.ParentWindow`, which the WPF control did
  not support. ADR 0130 still recreates; not revisited here.

## Not verified, and open points

- **Input-queue attachment.** Windows attaches the input queues of threads whose windows are in a
  parent/child relationship across threads (`AttachThreadInput` semantics). The browser's child window is
  parented to our UI-thread window either way, as before this change. Our WebView2 thread owns no visible
  window. Keyboard and focus behaviour with **real** input (typing, Tab in and out, Alt shortcuts, IME) was
  not tested: the owner works on this machine, so no test takes focus or sends OS input. CDP-synthesized input
  in `TabEditorTests` passes. The full FlaUI suite (`Folio.UiTests`, real Folio.exe, `FOLIO_NO_ACTIVATE=1`) passed once; it drives the app through UIA, not keyboard input to the page.
- Measured in Debug on one machine with a CPU burner on 2 cores, and with a frozen browser process. Real CI
  starvation was not reproduced locally at the 541 ms level (local starvation is milder). The
  frozen-browser test is the deterministic stand-in.
- `ThreadPriority.AboveNormal` on the UI thread is a scheduling choice. A UI thread that spins (a bug) would
  starve the page more than before. Not measured: its effect on page frame rate under load.
- Window close while a browser child still exists: the host window waits up to 2 s for the child to go. If
  it does not, it is destroyed anyway (the old synchronous path). Not seen in tests.
- Symbolization was not done (no debuggers installed; downloading PDBs needs the owner's permission). The
  identification rests on exported names (`NtUserSetWindowPos`, `NtUserShowWindow`,
  `CoreWebView2Controller.set_IsVisible`) and module offsets.

## References

- ADR 0018 (per-tab WebView2, spare), ADR 0092 (the 250 ms bound), ADR 0130 (tab editor hosting),
  ADR 0134 (dispatcher-lock-free wakes), ADR 0123 (keyboard forwarding).
- WebView2 threading model: https://learn.microsoft.com/microsoft-edge/webview2/concepts/threading-model
- Code: `src/Folio.App.Wpf/WebHost/WebViewThread.cs`, `WebViewHostWindow.cs`, `EditorWebView.cs`,
  `AppWebEnvironment.cs`, `src/Folio.App.Wpf/UiThreadPriority.cs`.
- Test: `tests/Folio.App.Wpf.Tests/WebViewThreadTests.cs` (`BrowserFreezer`).
