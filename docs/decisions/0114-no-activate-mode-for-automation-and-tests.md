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
