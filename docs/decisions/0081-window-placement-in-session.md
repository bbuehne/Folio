# 0081. Window placement is stored in DIPs with its monitor's work area and fitted on restore

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.2 restores windows. Monitors change between sessions (a laptop undocked, a display unplugged, DPI changed). A
window restored at saved coordinates can end up off every screen. Core cannot call WPF or Win32 (SPEC 3), so the
decision of where a window goes must be made from plain numbers the shell supplies.

## Decision

- A window's placement is its normal (restored) bounds, whether it was maximized, and the work area of the monitor it
  was on, all in device-independent pixels in virtual-screen coordinates (`WindowPlacement`, `PlacementRect`).
- On restore the shell passes the current work areas (primary first) to `WindowPlacement.FitTo`:
  - a window that overlaps a work area is fitted inside the one it overlaps most (moved, and shrunk if larger);
  - a window that overlaps none keeps its offset inside its old work area and goes to the work area with the same
    rectangle if one exists, otherwise to the primary;
  - with no work areas, or invalid saved bounds, the placement is returned unchanged.
- A maximized window keeps `IsMaximized`; the shell restores its normal bounds first and then maximizes it on that monitor.
- Invalid (non-finite or non-positive) placements are not stored; the window then gets the shell's default placement.

## Consequences

- Restored windows are always fully visible, possibly moved or smaller than before.
- Per-monitor DPI conversion stays in the shell (DIPs in, DIPs out). Mixed-DPI setups may shift a window by the DPI
  ratio; acceptable for M1 and to be checked by eye with Folio.Snap.

## Alternatives considered

- **Store the Win32 `WINDOWPLACEMENT` blob:** WPF- and Windows-specific, opaque to Core tests, and a WinUI port would
  re-decide it anyway.
- **Restore exactly, let Windows fix it:** Windows does not move a top-level window back on screen for us.

## References

- SPEC 3, 5.2; ARCHITECTURE 2 (`IWindowManager` window bounds); ADR 0080
- Beads: folio-72m.4
