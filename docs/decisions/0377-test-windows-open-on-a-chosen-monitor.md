# 0377. Test-launched Folio windows open on a chosen monitor (FOLIO_TEST_MONITOR)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** owner request 2026-12-10 ("have the test launch the windows onto the 3rd monitor ... it rarely gets used"). Builds on ADR 0114 (no-activate mode).

## Context

UI tests (FlaUI), the wait-launch tests and Folio.Snap start real Folio processes. No-activate mode (ADR 0114) stops them taking the
keyboard, but their windows still appear on the primary monitor, over whatever the owner is working on. The owner works on this machine
while agents run tests, and asked for the windows to open on the third monitor, which is rarely used. In-process WPF tests
(`TestWindows.MakeNonActivating`) already place their windows off-screen and are unaffected.

## Decision

- New environment variable `FOLIO_TEST_MONITOR` (`Folio.Core.CommandLine.TestMonitor`). Value: a 1-based monitor number counting monitors
  left to right, then top to bottom, or `last` (the right-most). Anything else (empty, `0`, `off`, out of range) leaves placement alone.
- Folio honours it only in no-activate mode, which itself requires an overridden data directory: the owner's real Folio is never moved.
- What moves: a top-level window with no owner and no position of its own (a new window, or a dialog WPF would centre on the primary screen)
  is centred on the chosen monitor's work area before it is first shown (`ShellActivation.PlaceOnTestMonitor`, `SetWindowPos` in device
  pixels with `SWP_NOACTIVATE`). What does not move: restored session placements, tab tear-off windows and owned dialogs (they follow their
  owner), so session-restore and tear-off tests still see the bounds they set.
- The harnesses (`FolioApp`, `SessionRestoreTests`, `WaitLaunchTests`, `SnapRunner`) pass the caller's own value through and default to
  `last`. On a single monitor (CI's hosted runner) `last` is that monitor, so CI behaviour is unchanged.

## Consequences

- On the owner's machine (2560x1440, 2560x1440, portrait 1440x2560, all 96 DPI) test windows open centred on the portrait monitor.
  Verified by one launch: window at device pixels (5290, 896)-(6390, 1616), foreground window unchanged.
- To pick another monitor, set `FOLIO_TEST_MONITOR` before running tests (`2`, `1`, ...); `off` restores the old behaviour.
- A monitor with a different DPI from the primary makes WPF rescale the window after the move; untested here (all monitors are 96 DPI).
- Folio.Snap screenshots are taken of the window wherever it is; the third monitor is portrait and 1440 px wide, enough for the 1100 px
  default window, but a manifest that asks for a window wider than the work area would be clipped by Windows, not by Snap.

## Amendment (2026-12-11, folio-cat)

The quiet start of a primary started by `folio mcp` (ADR 0714 amendment) also honours `FOLIO_TEST_MONITOR`, only when the data
directory is overridden: `QuietStartFocusTests` runs that primary without no-activate mode, and its unplaced windows must still
open on the test monitor. A real profile never has an overridden data directory, so it is never moved.
