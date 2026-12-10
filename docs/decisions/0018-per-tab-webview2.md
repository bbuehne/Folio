# 0018. One WebView2 per tab, created lazily, with a spare and suspension

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Each tab needs an editor page (Monaco, preview, diff). Either every tab gets its
own WebView2, or one pooled WebView2 per window swaps documents in and out.
Facts (Microsoft Learn, checked 2026-12-09):

- WebViews created from environments with the same user data folder share one
  browser process; renderer processes may be shared.
- `TrySuspendAsync` requires `IsVisible == false`, pauses script timers and
  animations, lets the OS reuse renderer memory, is best effort (may return
  `false`), and the WebView resumes automatically when visible. Some APIs (for
  example `Navigate`) auto-resume it.

## Decision

- One WebView2 per tab, all from the app environment (ADR 0020).
- Create a tab's WebView on **first activation**, not at session restore.
- Keep **one pre-warmed spare** WebView with `editor.html` loaded to hide
  creation latency.
- **Suspend hidden tabs** after a delay with `TrySuspendAsync`.
- folio-7aq.2 measures memory with 20 open tabs. If it is unacceptable, add
  hibernation in M8 (dispose long-hidden WebViews, rebuild from Core, losing
  undo history).

## Consequences

- Monaco undo history, selections and scroll survive tab switches for free;
  each page maps exactly one document folder and has one remote-content policy.
- A page crash affects one tab's page (the renderer may still be shared).
- Higher memory than a pool.
- Not verified: what happens to host-to-page messages (`doc.applyEdits` from a
  background auto-reload) while a page is suspended, given that timers pause.
  folio-7aq.2 tests this; if messages stall, background tabs let Core apply
  edits and resync on activation, or resume the page first.

## Alternatives considered

- **One pooled WebView2 per window:** lowest memory, but every switch must save
  and restore view state, undo needs all models in one page, folder mappings
  change per document (needing reloads), and one crash takes down all tabs.

## References

- SPEC 5.1, 5.2, 5.10 (large files, performance)
- ARCHITECTURE 5.1, 5.4, section 11 item 5; ADR 0014, 0019, 0020
- Beads: folio-7aq.2; M8 epic folio-8gx
- Process model: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-model
- TrySuspendAsync: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.trysuspendasync

## Amendment 2026-12-10 (folio-72m.27): the spare is measured and built

ADR 0130 deferred the spare until it was measured. It was measured, and it is now built.

### What was measured

- **Question:** how long from "new tab requested" to the page's first `view.ready` (render-complete, ADR 0124), with and without a spare.
- **The spare:** a WebView created in advance, navigated to `editor.html` and handshaken (`bridge.hello` answered), collapsed, with no `doc.open` yet. Monaco boots before the handshake (`main.ts`), so a handshaken spare has Monaco loaded.
- **"Requested"** means: make the spare visible and send `doc.open`.
- **Without a spare** the new tab does what ADR 0130 does: create the WebView2 from the ready environment, lock it down, load the page, handshake, `doc.open`.
- **Also measured:**
  - the UI thread's longest foreground wait in each window (`UiResponsiveness`, ADR 0092/0134);
  - the same during the spare's own creation and during environment creation (folio-6oh);
  - the private bytes one idle spare adds (`CoreWebView2Environment.GetProcessInfos`).
- **Setup:** Debug build, Windows 11, one machine (24 logical processors). "2 cores" means the test process was started with `start /affinity 3`; the WebView2 processes inherit it. No CPU-load helper was running.
- **Sources:**
  - `SpareWebViewMeasurementTests` (harness: `EditorWebView` in off-screen windows; 5 samples per cell; 1.5 s pause between samples; probe running);
  - `SpareEditorTests.Tab_open_to_render_complete_through_the_shell` (the shell's own path: view-model open, `WindowEditorHost`, session render-complete; 3 samples per cell; no probe).

Harness, time to `view.ready` and longest UI-thread wait in that window (median / max, ms):

| Scenario | Unconstrained: to view.ready | Unconstrained: UI wait | 2 cores: to view.ready | 2 cores: UI wait |
|---|---|---|---|---|
| New WebView, small doc | 490 / 630 | 54 / 133 | 532 / 650 | 77 / 157 |
| Spare, small doc | 43 / 66 | 5 / 10 | 57 / 62 | 6 / 9 |
| New WebView, 1 MB doc | 492 / 539 | 35 / 86 | 596 / 707 | 29 / 64 |
| Spare, 1 MB doc | 126 / 172 | 5 / 14 | 216 / 272 | 24 / 35 |

Other harness figures:

| Measure | Unconstrained | 2 cores |
|---|---|---|
| Spare's own creation to handshake: longest UI wait, median / max (small-doc rows; 1 MB rows) | 78 / 102; 17 / 47 ms | 42 / 81; 95 / 115 ms |
| First tab (browser up, no renderer yet), to view.ready, 1 sample | 822 ms | 1313 ms |
| Environment creation (the `PrewarmWhenIdle` work) | 26 ms, longest UI wait 42 ms | 17 ms, longest UI wait 25 ms |
| One idle spare beside one open tab | +1 renderer, +64.3 MiB private (GPU -12.8, browser -2.0: noise) | +1 renderer, +60.9 MiB (GPU -18.5) |

Shell path, file open to render-complete (median / max, ms):

| | Spare off | Spare on |
|---|---|---|
| Unconstrained, small | 391 / 416 | 53 / 54 |
| Unconstrained, 1 MB | 433 / 535 | 119 / 119 |
| 2 cores, small | 336 / 389 | 69 / 81 |
| 2 cores, 1 MB | 447 / 474 | 194 / 208 |

### Decision

Build the spare. The gain is clear in every cell:

- 250 to 475 ms less to first render.
- The foreground waits over 100 ms seen while a new tab opens (133 and 157 ms) are gone from that window.

They are not gone from the program. The spare's own creation still waits on the UI thread, up to 115 ms on 2 cores. It now happens when the dispatcher is idle, after a render, instead of when the user asked for a tab. folio-6oh still owns moving creation off the UI thread's wait path.

### How it works (implemented in `EditorHostService`, `WindowEditorHost` and `EditorWebView`)

**Creation**

- At most **one** spare per process.
- It is created at `ApplicationIdle` after an editor first renders. That is after first paint, and then again after each new editor renders.
- It goes into the editor panel of the window where that editor rendered, `Collapsed`.
- It is not created while memory is low (see Disposal).

**The spare page**

- `EditorWebViewOptions.OpenDocument` is null for the spare. The page loads and handshakes, and gets no `doc.open`.
- Its hello is `EditorHostContext.CreateHelloResult()`, the same app-wide theme, settings and shortcuts a session sends.

**Adoption**

- `Acquire` for a new tab in the spare's window builds the tab's `BridgeSession` on the spare's endpoint, then calls `EditorWebView.AssignDocument`.
- `AssignDocument` installs the session's hello for later reloads, and sends `doc.open` now if the page has already handshaken.
- One lock makes sure exactly one `doc.open` goes out per handshake, even if the handshake races with the assignment.
- A tab in another window does not take the spare. It gets a new WebView, as before. The next spare is then created in that window, and the old one is disposed.

**The cap (ADR 0130)**

- The spare counts against `MaxLiveEditors`. It exists only while fewer than the cap's number of editors are live.
- When live editors reach the cap, it is disposed.

**Disposal**

The spare is disposed when:
- memory is low, checked every 30 s. Low means `GlobalMemoryStatusEx` reports memory load of 90 % or more, or less than 1 GiB of physical memory available;
- its window closes;
- the editor service closes;
- the theme or settings change. Its handshake carried the old values, so it is replaced at idle.

**Visibility and focus**

The spare is never shown and never focused. It is collapsed, so its WebView2 window is hidden, and it gets no document and no focus call.

**Turning it off**

`FOLIO_SPARE_EDITOR=0` turns it off, for measurements.

### Tests

`SpareEditorTests` runs real WebView2 in non-activating windows. It covers:
- adoption: the same WebView, the right text, a new spare follows, and the next tab takes that one;
- never shown and no focus: the WebView2 HWND is not visible, the window's logical focus stays on a text field, and the foreground window is not ours;
- cap interaction across two windows, and disposal at the cap;
- memory pressure, theme change and window close.

No timing is asserted.

### Not verified, and open points

- Measured in Debug on one machine, with no CPU-load helper. Release builds and slower hardware were not measured.
- The harness's "new WebView" medians (490-596 ms) are higher than ADR 0130's 286 ms. In the harness each new tab gets a new test window, and the latency probe runs. The shell-path figures (336-447 ms, no probe) are the fairer baseline.
- Tabs opened back to back benefit only once: the next spare is made at idle. Examples are a burst of files, or the 20-tab test (median 317 ms).
- Page `log.write`/`error.report` events from the spare before adoption are dropped, with an Info diagnostic, because no session is attached yet.
- The 90 % / 1 GiB thresholds are a judgement call. A user who alternates windows rebuilds the spare on each switch of window. Neither was measured.
- `CoreWebView2.MemoryUsageTargetLevel = Low` on the idle spare could cut its cost. It was not tried; the cost on adoption is unknown.

## Amendment 2026-12-09 (folio-6oh): creation no longer waits on the UI thread

ADR 0135 moved every controller, and the environment, to a dedicated WebView2 thread. The spare's creation used to wait on the UI thread, up to 115 ms on 2 cores; that wait now happens on the WebView2 thread. So do the `ShowWindow` waits on tab switches and on dispose. The spare is kept for its time-to-render gain. It is no longer needed to keep creation off the user's path for responsiveness.
