# 0111. Window capture: PrintWindow(PW_RENDERFULLCONTENT), cropped to the visible frame, overlays for web surfaces, captured until stable

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Snap must capture the Folio window, including WebView2 content, without the
window being in front (ADR 0072: no real input, no foreground dependence).
Options: screen copy (BitBlt from the screen), `PrintWindow` with
`PW_RENDERFULLCONTENT` (2), or Windows.Graphics.Capture.

Measured on this machine (Windows 11 26200, 150 %, PerMonitorV2):

- `GetWindowRect` includes the invisible resize borders (11 px left, right,
  bottom). `DWMWA_EXTENDED_FRAME_BOUNDS` gives the visible frame.
- In the `PrintWindow` image, the DWM window border is drawn as 2 px of pure
  black on the left, right and bottom (not the title bar). Cropping to the
  frame left those 2 px lines; cropping left/right/bottom to the client rect
  (`GetClientRect` + `ClientToScreen`) and keeping the frame's top removes them.
- A scratch WPF + WebView2 (1.0.4370.26) test: `PrintWindow` from the UI thread
  does include WebView2 pixels, but the first composited frame can lag the
  page: captures were still white 2-10 animation frames after the page's own
  `requestAnimationFrame`, and not reproducibly.

## Decision

- `WindowCapture.CaptureFrame`: `PrintWindow(hwnd, dc, PW_RENDERFULLCONTENT)`
  into a compatible bitmap, cropped by `VisibleCrop` (top from the extended
  frame, other edges from the client rect), converted to a frozen Bgr32 bitmap.
- Every visible `IAutomationSurface` (ADR 0112) may return its own image
  (intended: `CoreWebView2.CapturePreviewAsync`); it is pasted pixel-exact over
  the window capture at the element's screen position, clipped.
- Stability: capture, wait 2 rendered frames, capture again, until two
  consecutive images are identical (max 20 attempts). `stable` is reported;
  Snap fails an unstable capture unless `--allow-unstable`.
- PNG is written with WPF's `PngBitmapEncoder` (Bgr24) to a temp name, then
  renamed. No new packages.

## Consequences

- Works with the window covered or behind other windows; minimized windows
  are restored first.
- The 2 px client crop drops the DWM border, which is not part of Folio's UI.
  On Windows 10 or other DPIs the crop is computed the same way but has not
  been checked by eye.
- The WebView2 overlay path is untested until a real surface registers.

## Alternatives considered

- **Screen copy:** needs the window on top and unobscured.
- **Windows.Graphics.Capture:** needs WinRT interop and a capture item; shows a
  yellow border on some builds; more moving parts for the same pixels.
- **Trim pure-black edges by scanning:** would also eat real black UI.

## References

- SPEC 8.2; ADR 0072, 0110, 0112
- PrintWindow: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-printwindow
- DWMWA_EXTENDED_FRAME_BOUNDS: https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute
- CapturePreviewAsync: https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.capturepreviewasync
- `src/Folio.App.Wpf/Automation/WindowCapture.cs`; Beads: folio-72m.12
