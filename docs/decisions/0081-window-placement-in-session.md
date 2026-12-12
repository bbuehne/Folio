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

## Amendment (folio-5vt): the Settings window

The Settings window is not part of a session, so its placement is not in `session.json`. The same model is kept per window
name in `State\window-placements.json` (`WindowPlacementStore`, `AppPaths.WindowPlacementsFile`; app state, not
`settings.json`, because it is machine-local and not a user preference). `WindowPlacementStore.GetFitted` returns the stored
placement through `WindowPlacement.FitTo` with the current work areas, so the rules above apply unchanged (off-screen, shrunk,
disconnected monitor goes to the primary). The shell saves it when the window closes (not on every move) and applies it before
the window is first shown; with nothing saved the window keeps the default centred on its owner. A damaged or invalid file is
"no placement" and the next close rewrites it; a failed write is ignored (the window opens at the default). A restored narrow
width shows the page-picker layout (ADR 0808) because the layout follows the window width. Dialogs and other windows may use the
same store by name.

## Alternatives considered

- **Store the Win32 `WINDOWPLACEMENT` blob:** WPF- and Windows-specific, opaque to Core tests, and a WinUI port would
  re-decide it anyway.
- **Restore exactly, let Windows fix it:** Windows does not move a top-level window back on screen for us.

## References

- SPEC 3, 5.2; ARCHITECTURE 2 (`IWindowManager` window bounds); ADR 0080
- Beads: folio-72m.4
