# 0114. No-activate mode: automation and UI test runs never take the foreground

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

UI test and Snap runs launch Folio many times. Each launch showed and activated
a window (WPF `Show` activates by default; single-instance opens call
`Activate`, and second launches call `AllowSetForegroundWindow`). With several
agents testing at once, the owner's keyboard focus was taken away constantly
and they could not work. Activation changes also close open menus (a WPF popup
closes when its app deactivates), which made menu-driven FlaUI tests flaky when
another process took the foreground. ADR 0072 already forbids real input in
tests; captures use `PrintWindow` (ADR 0111), which needs no focus.

## Decision

- `AutomationLaunchPolicy.NoActivate`: on when the data directory is overridden
  (`--data-dir` or `FOLIO_DATA_DIR`) **and** either `--automation` is given or
  `FOLIO_NO_ACTIVATE=1`. Never on for the real profile; any other value is off.
- In that mode (`Services.ShellActivation`, set once in `Program`):
  - main windows and the shell's dialogs get `ShowActivated = false`;
  - `BringToFront` restores (with `SW_SHOWNOACTIVATE` when minimized) and shows,
    but never calls `Activate`; the app's last-active window is updated with
    `NotifyWindowActivated` as an activating show would have done;
  - a forwarding second instance does not call `AllowSetForegroundWindow`;
  - error messages use the shell's own dialog (with an `OkButton`) instead of
    `MessageBox`, which always activates.
  - `ShellActivation.PrepareToShow` also sets `WS_EX_NOACTIVATE` on every main window and shell dialog.
    `ShowActivated = false` only covers `Show()`: when a tab's WebView2 editor appears, WebView2 focuses its own
    child window, which activates the top-level window and took the foreground on every opened file
    (seen 2026-12-10). The extended style stops that; the window can still be driven through UI Automation.
- Folio.Snap sets `FOLIO_NO_ACTIVATE=1` (besides `--automation`); the UI test
  launch helper (`FolioApp.Launch`, `StartProcess`) sets it for every launch.

## Consequences

- Test and Snap windows appear behind or beside the user's work without taking
  the keyboard. The UI tests therefore cover the no-activate path for window
  activation; the normal activating path is covered only by manual use.
- Windows' own common file dialogs still activate if a test opens one (none do
  today).
- Not verified: whether the OS still gives a fresh process the foreground in
  some edge case (for example the very first window when the launcher itself is
  in the foreground); `ShowActivated = false` maps to `SW_SHOWNA`, which should
  not activate.

## Regression guard (folio-72m.32)

`tests/Folio.UiTests/ForegroundGuard.cs` is an assembly-level xUnit before/after-test attribute, so every UI test
class is covered. A background thread polls `GetForegroundWindow` every 25 ms; when the foreground window belongs
to a `Folio.exe` process that started after the test run began, it records the window title and time, and the
test fails in its `After` step. Verified once by launching with `FOLIO_NO_ACTIVATE` removed: the smoke test failed
with the window title and timestamp (the experiment was reverted). Limits: a window that is foreground for less
than one poll interval can be missed, and a Folio the owner starts by hand mid-run would be reported.

## Alternatives considered

- **Run tests on a separate desktop or session:** the right long-term answer
  for CI, but needs setup outside this repo.
- **Minimize test windows:** `PrintWindow` and UIA still work, but restoring
  for checks would activate again, and the minimized layout differs.

## References

- ADR 0041, 0072, 0110, 0111
- ShowWindow commands: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-showwindow
- Window.ShowActivated: https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.showactivated
- Beads: folio-72m.12, folio-72m.32

## Amendment (2026-12-11, folio-cat)

Maximizing a restored window after showing it with `WindowState = Maximized` activated it within Folio's UI thread even with
`WS_EX_NOACTIVATE`; the foreground lock kept the foreground, so the foreground guard never saw it. Such windows are now maximized
with `ShellActivation.MaximizeWithoutActivation` (ADR 0714 amendment). The same quiet behaviour is used by the quiet start of a
primary started by `folio mcp`, on the real profile.

## Amendment (2026-12-11, folio-8gx.7): one choke point for activation

**Why.** ForegroundGuard saw a test Folio take the foreground twice in no-activate mode:
- once in the CrashRecoveryTests background-thread crash test;
- once in `ShellTests.A_waiting_second_launch_exits_0_when_its_tab_is_closed` (window `alerts.md - Folio`).

The cause was **not confirmed**. Each test was run 5 times alone with temporary logging of `WM_ACTIVATE`,
`WM_ACTIVATEAPP`, `WM_NCACTIVATE` and `WM_SETFOCUS` on every no-activate window. No run reproduced it, and Folio never
activated a window, not even inside its own UI thread. The foreground stayed with the owner's window throughout. In those
runs the owner was at the machine, so the foreground lock (200 s on this machine) was in force.

The likely condition is one where Windows lets a background process take the foreground: no input for longer than the lock
timeout (the second failure happened late at night, during an unattended full run), or a foreground right inherited from
the process that started the run. Then any activation request succeeds, including one that is normally refused without a
trace. The activating paths in the code were all guarded, but each one was guarded separately, and some checked
`NoActivate` instead of `IsQuiet`.

**Decision.**
- **One choke point.** Every shell call that can give a Folio window the foreground now goes through
  `Services.ShellActivation`, which skips it while `IsQuiet` is true (no-activate mode or a quiet start):
  - `TryActivate(window)` replaces `Window.Activate()` in `MainWindow.BringToFront`, in the presenters of the command
    palette, Quick Open, Settings and the Welcome, and in `QuietStart`'s click hand-over;
  - `AllowForegroundFor(pid)` replaces the second launch's `AllowSetForegroundWindow`;
  - `ShowError(owner, title, message)` replaces `MessageBox.Show` in `DialogService` and `PrimaryShell`;
  - `RestoreToNormal(window)` replaces `WindowState = Normal` in `WindowManager.MoveWindow`. Setting `WindowState`
    activates the window; when quiet, `RestoreToNormal` uses `SetWindowPlacement` with `SW_SHOWNOACTIVATE` instead.
- **A source check keeps it that way.** `ActivationChokePointTests` fails if code in `src/Folio.App.Wpf` other than
  `ShellActivation.cs` and `NativeMethods.cs` calls `Activate()`, `AllowSetForegroundWindow`, `SetForegroundWindow` or
  `MessageBox.Show`.
- **A permanent diagnostic.** In no-activate mode every window prepared by `PrepareToShow` is watched. If it gets
  `WM_ACTIVATE` (active) or `WM_ACTIVATEAPP` (true), Folio logs a warning in category `Folio.Activation` with the
  foreground window and the managed stack. If a stack holds only the message loop, another process did the activating.
  The next ForegroundGuard failure therefore has a cause to read in that test's Folio log (`<data-dir>\local\Logs`).
- **Stronger checks in the two affected tests.** Both now run `FolioActivationWatcher` (from `QuietStartFocusTests`),
  which also fails on activation inside Folio's own UI thread, so a regression shows even while the owner is typing. Both
  also assert that the main window still carries `WS_EX_NOACTIVATE` (`FolioApp.AssertNoActivateStyle`). ForegroundGuard
  is unchanged.

**Normal mode is unchanged.**
- A second launch from Explorer or a terminal still calls `AllowSetForegroundWindow` for the primary, and the primary
  still brings its window forward.
- The palette, Quick Open, Settings and the Welcome are still activated.
- Errors still use a MessageBox.

The only behaviour change is during a quiet start (`folio mcp`, folio-cat). There the four presenters checked `NoActivate`
and could activate; they now follow `IsQuiet`, as the rest of the shell already did.

**Still open.**
- The cause itself is unconfirmed.
- An activation started by another process (for example the WebView2 browser process, or UI Automation) is not stopped by
  this choke point. It is only logged, and the guard and the watcher still catch it.
- Running test windows on a separate desktop remains the complete answer for unattended runs (Alternatives).
