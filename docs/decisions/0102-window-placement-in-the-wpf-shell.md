# 0102. Window placement in the WPF shell: DIPs from WPF, work areas per monitor DPI

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

ADR 0081 stores placement in DIPs with the monitor's work area and fits it with `WindowPlacement.FitTo`. The shell
must produce those numbers and apply them. Folio is per-monitor-v2 DPI aware (app.manifest). WPF keeps `Left`, `Top`,
`Width`, `Height` in DIPs and, while maximized or minimized, sets them to the restore bounds; `RestoreBounds` returns
the normal rectangle (dotnet/wpf `Window.cs`, checked via Context7).

## Decision

- `WindowViewModel.Placement` holds the placement. `WindowPlacementTracker` (shell) applies it before the first
  `Show` (manual startup location, normal bounds, then `WindowState = Maximized` if it was maximized, so Windows
  maximizes it on the monitor holding the normal bounds), and records it on `LocationChanged`, `SizeChanged`,
  `StateChanged` and `ContentRendered`.
- Recorded bounds: `Left`, `Top`, `ActualWidth`, `ActualHeight` when normal; `RestoreBounds` when maximized. A minimized
  window keeps its last placement (a window is never restored minimized).
- Work areas: `EnumDisplayMonitors` + `GetMonitorInfo` (rcWork, physical pixels) divided by that monitor's effective
  DPI / 96 (`GetDpiForMonitor`), primary first (`MonitorInterop`). A window's own work area comes from
  `MonitorFromWindow`. On restore all current work areas go to `FitTo`.
- A window with no stored placement uses WPF's default position, as before.

## Consequences

- Verified on the dev machine (single monitor): a 900 x 600 DIP window round-trips within 2 DIPs, and a maximized
  window comes back maximized (FlaUI `Windows_come_back_with_their_placement_and_maximized_state`).
- Not verified: mixed-DPI multi-monitor setups and a taskbar on the left or top (`RestoreBounds` uses workspace
  coordinates). Both may shift a window; check by eye with Folio.Snap when such a setup is available.

## Alternatives considered

- **Win32 `GetWindowPlacement`/`SetWindowPlacement`:** physical pixels and workspace coordinates; converting to DIPs
  needs the same per-monitor DPI logic and bypasses WPF's own size bookkeeping.
- **Track placement only at exit:** a crash would lose every move since the last launch.

## References

- SPEC 5.1; ADR 0081, 0100; app.manifest (PerMonitorV2)
- https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Window.cs
- Beads: folio-72m.20
