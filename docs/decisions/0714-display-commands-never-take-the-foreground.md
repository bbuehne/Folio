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
