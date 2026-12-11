# 0378. Folio.Snap runs registry commands over the automation pipe and captures owned windows

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** `folio-wju` (found at Gate M5). Extends ADR 0110 (automation protocol), 0111 (capture), 0113 (Snap), 0376 (afterLoad steps).

## Context

Folio.Snap drives the app through UI Automation patterns only (ADR 0376). Two things in the M5 UI are out of its reach:
the outline panel's toggle is a page button (Chromium exposes no Invoke pattern; the MSAA default action returned but did nothing in
no-activate mode, and a faked click is not acceptable), and View > Toggle Outline is a submenu item that has no expand step. Quick Open is
a window of its own (`QuickOpenWindow`, AutomationId `QuickOpen`), and `automationCapture` captures only a main window by id.

## Decision

- Two new automation pipe messages, both only reachable in an `--automation` launch with an overridden data directory (the existing
  `AutomationEndpoint` rule; nothing else was opened):
  - `automationRunCommand { windowId, commandId }` -> `automationDone`. The shell looks `commandId` up in the same `ICommandRegistry` the menus,
    the palette and `command.invoke` use and runs it with no argument. An unknown or disabled command, or a window that is not the most
    recently used one (commands act on that window; the registry has no window argument), is `error invalidRequest` with a message.
    The id is checked on the wire (`AutomationProtocol.IsValidIdentifier`: an ASCII letter, then letters, digits, `.`, `_`, `-`, at most 128
    characters) before the shell sees it; a command id from a manifest is data, never a path, script or expression.
  - `automationCaptureOwned { windowId, automationId, timeoutMs }` -> `automationCaptured`. Waits (polling a condition, bounded by `timeoutMs`)
    for a loaded window owned by that window with that AutomationId, waits for the shell to render it, and captures it with the same
    `PrintWindow` path and the same two-identical-frames rule as the main window (`error timeout` if it never appears).
- Manifest: a `command` step (`{ "step": "command", "id": "view.toggleOutline" }`, no other property) and a shot option
  `"captureWindow": "QuickOpen"` (an AutomationId; the shot must have `afterLoad` steps, since something has to open the window). UIA
  searches (`waitElement`, `invoke`, `setValue`) also start from the `QuickOpen` window, so `setValue QuickOpenQuery` works.
- No whitelist of commands. Any registered command can be run, including ones that open a modal dialog (which would hold the UI thread until
  the pipe's 120 s cap answers `timeout`). The harness is a developer tool that already opens files and quits the app; a second list of "safe"
  command ids would have to be kept in step with the registry.

## Consequences

- The M5 manifest has outline shots for Markdown and HTML and a Quick Open shot, light and dark.
- Quick Open's capture has no WPF menu or toolbar, so the blank-chrome check (ADR 0379) does not apply to `captureWindow` shots.
- Verified by: Core protocol tests (round trip, validation before the shell, malformed, unknown outside automation), Snap manifest tests,
  and two FlaUI-hosted Snap integration tests that run the real Snap against the real Folio (a command opens Quick Open and it is captured;
  an unknown command fails with the shell's message).
- Not verified: a command that shows a modal dialog; two windows at once (the window check refuses a window that is not the most recent one).
