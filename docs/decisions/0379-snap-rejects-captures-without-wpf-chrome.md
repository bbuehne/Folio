# 0379. Folio.Snap rejects a capture that has no WPF chrome

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** `folio-b21`. Extends ADR 0111 (capture) and 0113 (Snap).

## Context

Once, on 2026-12-10, every Snap capture showed only the WebView2 content: the WPF menu, toolbar, tabs, sidebar and status bar were white
with black blocks. It was not reproduced afterwards (the same exe and manifest captured full chrome on monitors 1 and `last`, and in
every M5 run since). The unverified guess is a sleeping third monitor (`FOLIO_TEST_MONITOR`), where DWM does not present WPF's surface
while the WebView2 composition is still captured. Whatever the cause, Snap saved the bad images without a word.

## Decision

- After each main-window capture, Snap decodes the PNG and checks one band: the rows under the title bar (34 to 100 DIP, at the scale
  implied by the PNG width over the shot width), where the menu bar and the Raw/Rendered/Split toolbar are. Fewer than 40 distinct colours
  there means no chrome. Real chrome there has hundreds (the 62 committed screenshots other than dialogs have at least 612); a missing
  render is one or two flat colours. The title bar is excluded on purpose: the system draws it and it would survive a failed WPF render.
- A blank capture is not saved. It is moved to `rejected-<shot>-<n>.png` in Folio.Snap's temporary folder, the shell is waited on for
  render-complete again, and the window is captured once more. A second blank capture fails the shot (exit 1) with a message naming both
  rejected images and the monitor hint; nothing is written to the output folder for it.
- The rule (`ChromeGuard`) and the band test (`ChromeCheck`) are separate from the runner, so both are unit tested without a Folio process.
- Not applied to dialog captures (restore notice) or `captureWindow` shots: they have no menu bar or toolbar.
- Not done: a second capture method (for example rendering the WPF visual tree with `RenderTargetBitmap` and comparing). The incident
  cannot be reproduced, so it is not known whether such a render would differ from `PrintWindow` in that state.

## Consequences

- Folio.Snap now needs the WPF imaging classes to decode PNGs (`UseWPF` in `Folio.Snap.csproj`; a framework reference, no package, so no
  `THIRD_PARTY_NOTICES` change). No window is ever created. `UseWPF` removes the implicit `System.IO` and `System.Net.Http` usings; the project re-adds them.
- Limits: the check says "this band is flat", not "this band is right"; chrome drawn wrongly but not flat passes. It was tested on synthetic
  bitmaps (a white capture, white with black blocks like the incident, a flat band under an intact title bar, the threshold edges) and
  against every committed main-window screenshot; it has not seen a real blank capture.
