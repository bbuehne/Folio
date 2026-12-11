# 0714. Display commands never take the foreground

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-8mi (SPEC 5.9); related ADR 0114 (no-activate mode)

## Context

An agent calls `open` while the person is typing elsewhere. Folio's normal open path activates the target window
(`BringToFront`), and a WebView2 editor focusing itself as a tab appears activates its top-level window too (seen with
UI tests, ADR 0114). The task asked whether opening should activate the window.

## Decision

**No.** A display command never activates a window:

- A new window is created through `WindowManager.NewWindowQuietly`: shown with `ShowActivated = false`.
- A minimized window is restored with `SW_SHOWNOACTIVATE` (`ShellActivation.RestoreWithoutActivation`). A window behind
  others is not raised.
- While a command works in a window that is **not** the foreground window, the window carries `WS_EX_NOACTIVATE`
  (`ShellActivation.Quiet`), so the editor focusing itself or the caret moving for a reveal cannot activate it. The
  style is removed when the command ends (after the render wait), so the user can click into the window as usual. A
  window that is already the foreground window (the person is in Folio) is left alone. In no-activate mode (tests) the
  style is permanent anyway.
- The open path does not call `ActivateWindow`/`BringToFront`; an already open file's tab is selected directly.
- `folio mcp` does not call `AllowSetForegroundWindow` for the primary (unlike a second launch, which wants the window
  forward).

## Consequences and residual risks

- The person keeps the keyboard; the new tab appears in place. They switch to Folio themselves.
- **Not verified on the real profile.** Every automated test runs in no-activate mode (FOLIO_NO_ACTIVATE=1 with a private
  data dir), where activation is suppressed globally; the end-to-end test proves the commands work and the assembly's
  foreground guard saw no Folio window take the foreground there. The quiet period on the real profile is verified by
  reasoning and code review only.
- Races: if another request opens the same file at the same moment, the shell's own path may activate (as a second
  launch would). A background primary started by `open` restores the previous session's windows the way any start does
  (ADR 0150), which may activate them; filed as a follow-up.
- Focus moving inside the WebView2 after the quiet period (a later reveal by the user) behaves as before.

## Amendment (2026-12-11, folio-cat): a primary started by `folio mcp` never takes the foreground

**Status:** Accepted (revisit)

### Context

`open` starts a background primary (ADR 0150) when no Folio runs. That primary restored the previous session and showed its
windows like any start: activated by `Show`, then `SessionCoordinator` activated the last active window through
`WindowManager.ActivateWindow` (`MainWindow.BringToFront` -> `Activate()`), restore notices came up in a `MessageBox`, and a
maximized window was maximized with `WindowState` (SW_SHOWMAXIMIZED). When the MCP client is the app the person is using, its
children may set the foreground, so on the real profile those windows could take the keyboard. Every test ran in no-activate
mode, which hid it.

### Decision

- **Restored windows are shown quietly; restore is not deferred.** Deferring restore would leave the previous session (and its
  hot-exit buffers) unrestored while the new primary tracks and writes its own session, which then must not overwrite or must
  merge the old one: a data-loss risk for a focus problem. The agent's file also belongs in the person's restored windows, not in
  a stray window that is reshuffled later.
- **`--quiet-start`** (hidden, only with `--background-primary`; `LaunchOptions.QuietStart`). `BackgroundPrimaryLaunch.Arguments`
  adds it for a `folio mcp` launch only. A `--wait` launch's background primary (git's editor, the person's own action) and every
  normal launch are unchanged.
- **The quiet start** (`Services/QuietStart.cs`, begun in `PrimaryShell.Run` before any window exists, not in no-activate mode,
  which is stricter). Until it ends: every window shown gets `ShowActivated = false` and, at `SourceInitialized`,
  `WS_EX_NOACTIVATE` plus `WS_EX_APPWINDOW` for a window with its own taskbar button (a no-activate window is otherwise left off
  the taskbar and Alt+Tab); `ShellActivation.IsQuiet` is true, so `BringToFront` restores with SW_SHOWNOACTIVATE and does not
  activate (this is the session restore's `ActivateWindow`), `ShowErrorAsync` uses the shell's own dialog, and dialogs do not move
  keyboard focus; the restore notices wait until it ends.
- **When the person later clicks Folio** the quiet start ends, once and for every window: a mouse button down on any Folio window
  (`WM_MOUSEACTIVATE`, the non-client and client button-down messages, `WM_PARENTNOTIFY` for a click in a child such as the
  WebView2 host), a Folio window becoming active while it is the foreground window (taskbar, Alt+Tab), or any launch of Folio
  (an open request on the pipe: the launch called `AllowSetForegroundWindow`, so its window comes forward as always). The style
  is removed from every window it was put on, the clicked window is activated as a normal click would (this process received the
  input), and the restore notices are shown. Later display commands use their own quiet periods as before.
- **Maximize without activation.** `WindowState = Maximized` activates the window within its thread even with
  `WS_EX_NOACTIVATE` (seen in `QuietStartTests`, and with the old code in no-activate mode by the watcher below). There is no
  non-activating maximize command, so `ShellActivation.MaximizeWithoutActivation` sets `WPF_RESTORETOMAXIMIZED` with
  `SW_SHOWMINNOACTIVE` through `SetWindowPlacement`, then restores with `SW_SHOWNOACTIVATE`. `ShellActivation.Show` uses it for
  every window shown with `ShowActivated = false` that should open maximized (quiet start, no-activate mode, a display command's
  new window).
- **Races.** Display commands wait until the session is restored (`DisplayHost.Attach(..., ready)`), so `open` during restore
  can no longer open its file in a window of its own and then meet the restored tab. `open` loads with
  `WindowViewModel.OpenDocumentAsync(path, bringForward: false, ...)`: when the file is already open, or another request opens it
  while this one loads (a second launch, the Open dialog), its tab is selected where it is and no window is activated. An
  overlapping open started by another request keeps that request's own choice (a person's launch still comes forward).
- **Minimized window** (left unverified above): `RestoreWithoutActivation` brings a minimized window back in its previous state,
  maximized included, without activating it (window test).

### Tests

- Core: `--quiet-start` parsing; `folio mcp` adds it to the background start, `--wait` does not.
- ViewModels `DisplayOpenActivationTests`: an already-open or concurrently opened path selects the tab and activates no window
  with `bringForward: false`; the ordinary path still activates.
- App.Wpf `QuietStartTests`: which messages end the quiet start; the style; when to maximize after show; on real HWNDs of the
  test process: a tracked window is shown not active with the style, which comes off at the end; the quiet maximize; the
  minimized restore (normal and maximized).
- UiTests `QuietStartFocusTests`, **not in no-activate mode**: `folio mcp` (FOLIO_NO_ACTIVATE removed, private data dir) starts a
  real Folio that restores a seeded session (one window placed by FOLIO_TEST_MONITOR, one maximized on the test monitor and
  last active), then shows a restored file and a new one; and the same without a session (new window). A watcher fails the test
  if a Folio window becomes the foreground window or **the active window of its own UI thread** (GetGUIThreadInfo). The
  second check does not depend on Windows' foreground lock, so it sees an activation attempt even where the lock would have
  refused the foreground. It was shown to catch one: with the old maximize and the old no-activate path it reported the restored
  maximized window as active, while the foreground guard saw nothing (a temporary edit, reverted).

### Not verified

- That the real profile, started from an MCP client the person is using, keeps the foreground. On this machine the foreground
  lock timeout is at its maximum (SPI_GETFOREGROUNDLOCKTIMEOUT 2147483647 ms), and whether the test's processes held the right
  to set the foreground is not known; the foreground never moved in any run. The tests therefore rely on the in-thread
  activation check above: in-thread activation is what becomes a stolen foreground in a process that has the right.
- Ending the quiet start by a real click, the taskbar or Alt+Tab: tests never send input. In particular whether a click inside
  the WebView2 area reaches Folio as `WM_PARENTNOTIFY` (if not, a click on the tab strip, menu or title bar ends it), and whether
  the taskbar button activates a `WS_EX_NOACTIVATE | WS_EX_APPWINDOW` window (if not, a click in the window does).
- The short minimize/restore animation of the quiet maximize, by eye.
