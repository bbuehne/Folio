# 0827. Window tests and screenshots stop clearly when the displays sleep

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16
- **Task:** folio-8gx.14, folio-fwz
- **Builds on:** [ADR 0072](0072-shell-ui-testing-without-foreground-input.md) (UI tests without foreground input),
  [ADR 0113](0113-folio-snap-cli-and-manifest.md) (Folio.Snap), [ADR 0114](0114-no-activate-mode-for-automation-and-tests.md)
  (no-activate mode), [ADR 0377](0377-test-windows-open-on-a-chosen-monitor.md) (test monitor),
  [ADR 0379](0379-snap-rejects-captures-without-wpf-chrome.md) (blank-chrome check)

## Context

The owner works on this machine and its monitors power off when idle. Then fresh WPF windows are not drawn: FlaUI menu tests
time out ("Menu item view.zoomIn did not appear under Menu_View", 16 Settings tests on 2026-12-12), and PrintWindow captures
come back white with only the system title bar, or all black (Quick Open). Folio.Snap's main-window check caught a blank main
window, but two Settings shots (`captureWindow`) were saved white with exit 0 on 2026-12-16 (folio-fwz): the owned-window check
counted colours over the whole image, and the title bar's caption text alone has enough of them.

## Decision

1. **One display check, in Folio.Snap** (`DisplayCheck`, `DisplayPowerSignal`, `RenderProbe`), used by Snap before it starts
   Folio and by the UI tests through `Folio.Snap --check-display` (exit 0 go, 3 stop). Snap already references WPF; the UI test
   project does not, and running Snap keeps one implementation.
2. **Signal:** `GUID_CONSOLE_DISPLAY_STATE` (0 off, 1 on, 2 dimmed) through `PowerSettingRegisterNotification` with a callback
   (powrprof.dll; no window or message loop). Microsoft Learn documents that the callback runs immediately after registration
   with the current value; it is unregistered right after. Chosen over `GUID_MONITOR_POWER_ON` (Microsoft says new code should
   use the console state), over `GetDevicePowerState` (needs a device handle for the monitor, not a session answer) and over
   `CallNtPowerInformation` (no display state).
3. **Render probe:** a 40 x 40 WPF window of one colour, shown without activation on the test monitor, captured with
   `PrintWindow(PW_RENDERFULLCONTENT)` until half the capture is that colour (5 s at most). It has to be WPF/DirectX: a GDI
   window paints through WM_PRINT even with the display off and would not show the failure.
4. **The probe decides, the signal explains.** Drawn: go (also when the signal says off: remote sessions and monitorless CI
   runners can report the console display off while drawing fine; a note is printed). Not drawn or failed: stop when the signal
   is off or unknown; only warn when it is on or dimmed, so a probe fault cannot block every UI test on a machine whose display
   is on.
5. **UI tests:** an xUnit v3 assembly fixture runs the check once. A failed check fails every test at once with the same
   message ("The display is off/asleep: window tests cannot run; wake the screen and rerun."). Tests are never skipped or passed.
6. **Snap's owned-window check** looks only below the title bar (top 34 DIP at the scale `GetDpiForWindow` reports for Folio's
   windows; the top third when no window is found).
7. Nothing in the check wakes the display (no `SetThreadExecutionState`), moves the mouse, sends input or takes focus.

## Verification and limits

- Verified on the owner's machine with the displays asleep (2026-12-16): signal off, probe window never drawn (centre pixel
  `#000000`, though WPF raised ContentRendered), exit 3 with the message. This matches the incidents.
- Update 2026-12-16 (folio-gat): the drawn case is now verified on the CI runner and on the owner's machine. The probe was first
  placed by passing GetMonitorInfo's device pixels to WPF's Left and Top (DIPs), which put it off screen on a 150 % monitor; it is
  now moved with SetWindowPos in device pixels before it is shown.
- Not verified: the probe's drawn case (the displays stayed asleep during the work); the signal and probe on the GitHub-hosted
  runner. The first CI run is the check. If the CI runner reports the display off or unknown and the probe fails there, every
  UI test fails with the display message: then revisit (for example decide on the signal only when it is off, or fix the
  probe), never skip.
- The probe window is visible for about a tenth of a second in a corner of the test monitor when the display is on.
- A locked or disconnected session is not detected as such; if windows are not drawn there and the signal says on, the run
  goes ahead with a warning.
