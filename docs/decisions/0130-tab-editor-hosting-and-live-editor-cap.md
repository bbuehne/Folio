# 0130. Tab editors: one panel per window, created on first show, capped at 8 live

- **Status:** Accepted. The cap is the owner's decision (q5, 2026-12-09). The rest is Accepted (revisit).
- **Date:** 2026-12-09
- **Task:** folio-72m.22. Implements the steps of ADR 0018 and ADR 0090 for the shell.

## Context

ADR 0018 settled on one WebView2 per tab, created lazily, with suspension and a pre-warmed spare.
ADR 0090 settled on one `AppWebEnvironment` per process. Neither said three things:

- where a tab's WebView lives in the WPF tree;
- what happens when a tab moves to another window;
- how many WebViews may stay alive.

WPF's `TabControl` with a `ContentTemplate` keeps one content tree per control. It changes only the `DataContext` when the user switches tabs. If each tab's WebView were the template's content, every tab switch would re-parent a WebView2 HWND.

## Decision

**Hosting**

- The editor area of the tab template holds an `EditorHostPanel`, a Grid.
- Each window has a `WindowEditorHost`. It puts every live editor of that window's tabs into the panel. Only the active tab's editor is `Visible`; the others are `Collapsed`.
- A tab switch therefore only flips Visibility. Nothing is re-parented. If WPF ever builds a new panel, `AttachPanel` moves the editors across.

**Lifetime**

- A tab's editor is created when the tab is first shown. It is an `EditorWebView` plus a `BridgeSession` (ADR 0131), owned by the app-wide `EditorHostService`.
- `EditorHostService` holds the one `AppWebEnvironment`. It calls `PrewarmWhenIdle` at application startup, which runs once the dispatcher is idle after the first window rendered.
- An editor is disposed in these cases:
  - its tab closes;
  - its tab leaves the window;
  - its window closes;
  - the cap evicts it.

**Moving a tab between windows: recreate, do not move**

- The source window releases the editor. The target window creates a new one when the tab is shown, from Core's text and the tab's saved view state ("monaco" blob, ADR 0131).
- The only thing lost is the page's undo history.
- Re-parenting a WebView2 HWND across top-level windows would need `ParentWindow` changes outside the WPF control's support, and its own crash handling. Recreating costs about 260 ms (see Measurements).

**Suspension**

- A hidden editor calls `TrySuspendAsync` after 30 s (`EditorHostOptions.SuspendDelay`).
- Showing it again calls `Resume`.

**Cap: owner decision q5, 2026-12-09**

- At most `MaxLiveEditors` editors hold a WebView. The default is **8**.
- It is configurable through `EditorHostOptions`. The environment variable `FOLIO_MAX_LIVE_EDITORS` (1-64) overrides it, for measurement.
- Past the cap, the least recently shown *hidden* editors are disposed. Core keeps the text, and the editor is recreated when its tab is shown.
- Shown editors are never evicted. With more windows than the cap, the live count can therefore go above it.

**Pre-warmed spare: deferred**

- The ADR 0018 spare is not built. Measured on this machine, a new tab renders in a median of 286 ms after the first one; most of that is page and Monaco boot.
- A spare could hide that, but it would cost:
  - a renderer kept permanently (roughly 60 MiB, from the per-renderer figure below);
  - an adoption path, in which the page connects first and receives `doc.open` later.
- A spare has not been measured. Measure it and decide before M1 closes, or in M2. The orchestrator should file the follow-up issue; this agent does not touch `.beads`.

**Failure**

- If the WebView2 Runtime or the environment fails, the tab shows a message in the editor area, with AutomationId `EditorFailure`.
- Save, Revert and Close keep working, because Core has the text.

**Automation**

- Each editor registers as an `IAutomationSurface` (ADR 0112) for its window.
- Render-complete is `view.ready` for the newest `doc.open` (ADR 0124).
- Capture uses `CapturePreviewAsync`, as PNG.

## Measurements

Debug build, Windows 11, this machine. Source: `TabEditorTests.Twenty_tabs_keep_eight_live_editors...`, in an off-screen window.

| Measure | Result |
|---|---|
| Tab open to render-complete | First, cold browser process: about 510-530 ms. Then median 286 ms, max 365 ms. |
| Switch to a live hidden tab, to first painted frame | Median 18 ms, max 29 ms. Includes one DevTools round trip. |
| Switch to a suspended tab, to first painted frame | 14 ms |
| Switch back to a disposed tab, to render-complete | 257 ms |
| 20 tabs, cap 8, 7 hidden tabs awake | 823 MiB private in total: renderers x8 535 MiB, GPU 223 MiB, browser 42 MiB, utility x2 21 MiB |
| 20 tabs, cap 8, hidden tabs suspended | 853 MiB private |

Suspension did not reduce private bytes in this measurement. The cap is what bounds memory: 8 renderers instead of 20. Suspension still stops script timers and rendering work in hidden pages.

## Consequences and unverified points

- Editors of evicted tabs lose their page undo stacks. Core's text and the saved view state survive.
- Not verified: what a *suspended* page does with a `doc.applyEdits` sent to it, for example an auto-reload while hidden. If the page answers late, `BridgeSession` reopens it from Core (ADR 0131), so text cannot diverge. The behaviour has not been exercised against a suspended WebView2.
- Measured on one machine. Numbers on other hardware will differ.

## Amendment 2026-12-10 (folio-72m.10, folio-72m.28)

- The *suspended page* caveat above is now tested: see ADR 0142.
- A moved or evicted tab's old editor first hands its last edits to Core (`doc.flush`), and only then is it disposed. Editors are released one by one, not by tab. See ADR 0141.
- Tab drag is described in ADR 0140.

## Amendment 2026-12-10 (folio-72m.27): the spare is built

The deferred spare was measured. It cuts tab open to render-complete from 336-447 ms to 53-194 ms (median, by size and core count). It is now built. ADR 0018's amendment has the numbers and the full design. For hosting and the cap:

- The spare sits, `Collapsed`, in the `EditorHostPanel` of one window. `AttachPanel` moves it along with the editors.
- `Place` recognises an editor built on the window's spare and leaves it where it is, so nothing is re-parented.
- A new tab in another window does not take the spare. Re-parenting a WebView2 across top-level windows is still avoided, as for moved tabs.
- The spare counts against `MaxLiveEditors`. It exists only while fewer than the cap's number of editors are live, and it is disposed when the cap is reached. With 8 or more live editors there is no spare.
- When the window closes, its spare is disposed.

## Amendment 2026-12-09 (folio-6oh): editors are hosted through a child window, controllers on their own thread

`EditorWebView` no longer contains the WPF `WebView2` control. It hosts a plain child window (`WebViewHostWindow`) on the UI thread. The controller lives on the WebView2 thread with that window as its parent (ADR 0135). The tab switch is still a Visibility flip. The UI thread posts the change to `Controller.IsVisible` and does not wait for it. Moving a tab between windows still recreates the editor. Re-parenting is now technically possible (`Controller.ParentWindow`), but it was not adopted.
