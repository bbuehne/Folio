# 0110. Automation channel: six versioned pipe commands, only with --automation and a data-dir override

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0028 put Folio.Snap's commands on the instance pipe behind `--automation`
but left the message set open. The pipe protocol v1 (ADR 0041) is one request
per connection after hello/welcome, frames up to 1 MiB, strict JSON, new types
advertised through welcome capabilities, and `unknownType` for anything else.
CLAUDE.md requires automation to run with `--data-dir`/`FOLIO_DATA_DIR`, never
on the real profile.

## Decision

- `--automation` is a hidden flag (not in `--help`), rejected with `--wait` and
  with an inline value. `AutomationLaunchPolicy` makes the app exit with code 2
  when it is set without a data-dir override, and `AutomationEndpoint.Create`
  throws for a non-overridden `AppPaths` as a second guard.
- Only then does the primary's welcome carry the capability `"automation"`
  and accept these request types (payload limits in `AutomationProtocol`):
  - `automationOpenWindow {paths[0..16], viewMode?: raw|rendered|split, width 320..7680, height 240..4320}`
    → `automationWindowOpened {windowId, tabCount, activeViewMode?}`
  - `automationSetTheme {theme: light|dark}` → `automationDone`
  - `automationWaitRendered {windowId, timeoutMs 1..600000}` → `automationRendered {windowId, surfaceCount}`
  - `automationCapture {windowId}` → `automationCaptured {path, pixelWidth, pixelHeight, stable}`
  - `automationCloseWindow {windowId}` → `automationDone`
  - `automationQuit {}` → `automationDone` (the exit is posted after the reply)
- Paths must be fully qualified and pass the same resolution as the command
  line; windowId is 32 lowercase hex. Validation happens in Core before the
  shell sees anything (`invalidRequest` or `malformed`).
- Errors use the v1 codes: `invalidRequest` (bad argument, unknown window,
  file the shell would refuse with a dialog), `timeout` (command limit, 120 s,
  or the render wait plus 10 s), `rejected` (anything else in the shell; the
  server keeps serving), `shuttingDown`.
- A server without automation (old build, or not started with the flag)
  answers every automation type with `unknownType`; `AutomationClient` checks
  the capability first and throws `AutomationUnavailableException`.
- The window size is in DIPs; the PNG is in device pixels.
- Captures are written under the data dir (`local/Automation/Captures`), never
  to a caller-chosen path: the app writes nothing outside the data dir. Snap
  moves them.
- The UI Automation render-state mirror from ADR 0028 is not built here; it
  belongs to the render-complete work (folio-7aq.18).

## Consequences

- Snap is a thin client; FlaUI tests could use the same commands later.
- New commands need a new type name plus capability check; v1 stays.
- Missing/binary/too-large files are refused up front because the shell would
  otherwise block on a modal error dialog with no one to click it.

## Alternatives considered

- **Capture by UI Automation (ADR 0028's plan):** UIA gives no pixels; FlaUI's
  capture is a screen copy, which needs the window on top (ADR 0072 forbids
  relying on foreground).
- **Caller-chosen output path:** would let the pipe write anywhere the user can.

## References

- SPEC 8.2, 5.3; ADR 0028, 0041, 0072; ADR 0111-0113
- `src/Folio.Core/Ipc/AutomationProtocol.cs`, `AutomationEndpoint.cs`, `AutomationClient.cs`
- Beads: folio-72m.12

## Amendment (folio-72m.24): two dialog commands

Two more request types, same rules as the six above (only with `--automation`, one request per connection):

- `automationCaptureDialog {timeoutMs 1..600000}` -> `automationCaptured`. Waits for a modal shell dialog
  (`ShellDialog`: restore notice, errors, prompts in no-activate mode), lets it lay out, and captures that window with
  the same stable-frame rule as `automationCapture`. `timeout` if none opens in time.
- `automationDismissDialog {}` -> `automationDone`. Closes the open dialog as if cancelled; `invalidRequest` when none is open.

Why: the session-restore notice is shown at startup, modally, before any command can name a window; no window id
exists for it. `ShellDialog.Current` and `ShellDialog.DialogLoaded` (UI thread) let the host find it without polling.
