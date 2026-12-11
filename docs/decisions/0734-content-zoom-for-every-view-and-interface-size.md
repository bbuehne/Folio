# 0734. Content zoom for every view of a tab, interface size for the shell, Windows text size

- **Status:** Accepted (revisit)
- **Date:** 2026-12-11
- **Task:** folio-4x5.16 (owner request 2026-12-11: "I would also like a setting to scale the views for those of us with
  declining eyesight.")
- **Amends:** ADR 0123 (zoom steps and who owns the zoom keys), ADR 0050 (meaning of `editor.zoom`), ADR 0406 (Ctrl+0 in
  the HTML view).

## Context

Before this change only Monaco (raw) and the diff editor honoured zoom: ADR 0123 zoomed the page's editor font in steps of 0.1,
per page, and `editor.zoom` was only the start value of that font zoom. The rendered preview, the CSV view, the isolated HTML
view (a separate WebView2 with no bridge, ADR 0400) and the WPF chrome did not scale at all. Windows' own "Text size" setting
(Settings > Accessibility) was ignored. SPEC 5.2 asks for "zoom per view (Ctrl+wheel, Ctrl+0 reset)".

## Decision

### 1. Content zoom: one zoom per tab, for every view of it

- **Per tab, all views.** A tab has one content zoom that applies to Raw (Monaco font size), Rendered and Split (both panes:
  editor font and preview), the diff view (both diff editors), the CSV table and the isolated HTML view. Split shows one zoom
  in both panes, so scroll sync keeps working (Playwright checks it at 200%). "Per view" in SPEC 5.2 is read as "per tab": a
  tab is the view of one document; a zoom per pane of Split would make the two halves disagree.
- **`editor.zoom` stays the key** (no migration): it is now "the zoom every view starts at". A tab that was never zoomed on its
  own follows it live (a change in Settings or settings.json re-zooms those tabs). Ctrl+0 / View > Reset Zoom returns a tab to
  it. A tab zoomed with Ctrl+=/-/wheel keeps its own zoom when the setting changes; when the setting reaches the tab's zoom the
  tab follows the setting again.
- **Steps:** Chromium's preset zoom factors (25, 33, 50, 67, 75, 80, 90, 100, 110, 125, 150, 175, 200, 250, 300, 400, 500%),
  the same list in Core (`ZoomLevels.Steps`) and the page (`ZOOM_STEPS`); the isolated HTML view's own Ctrl+wheel uses the
  same steps, so every view moves alike. Range 25%..500% (the existing `editor.zoom` range, wider than the 50%..300% asked for).
- **Saved with the session:** the tab's own zoom is a `zoom` blob in its view state (`EditorViewStates.ZoomBlob`); no blob means
  "follows the setting". Sessions saved before this change have only the page's zoom inside the `monaco` blob: on restore it
  becomes the tab's own zoom when it differs from the setting (`AdoptPageZoomFromOlderSession`).
- **Who owns it:** the host. `DocumentTabViewModel.ContentZoom/EffectiveZoom` is the truth. View > Zoom In / Zoom Out /
  Reset Zoom are registry commands (`view.zoomIn` Ctrl+Plus, `view.zoomOut` Ctrl+Minus, `view.zoomReset` Ctrl+0). The editor
  page forwards those three chords like every command gesture (ADR 0123 already let the host take the zoom keys). Keys the page
  still handles itself (Ctrl+Shift+=, numpad plus/minus/0, Ctrl+wheel) change the page's zoom, which reports it in `view.state`;
  the host takes it as the tab's zoom. The host sends a new zoom with the new event **`view.setZoom {docId, zoom}`** (M7) and
  in `doc.open.viewState.zoom`. `EditorSettings` gains optional `defaultZoom` (the setting, so the page's own Ctrl+0 resets to
  it) and `interfaceScale` (below).
- **Isolated HTML view:** WebView2 `CoreWebView2Controller.ZoomFactor` (checked in the WebView2 reference: a host-set factor is
  the default across navigations and Ctrl+0; a user zoom raises `ZoomFactorChanged` and lasts for the page only). The view sets
  the tab's zoom as host zoom, so reloads keep it. A user zoom (Ctrl+wheel, pinch; `IsZoomControlEnabled` stays on) becomes the
  tab's zoom and is set back as host zoom; a factor change while Folio's navigation is in flight (WebView2's per-site memory) is
  undone. The zoom keys in that view go to the same commands (`HtmlViewKeys`); Ctrl+0 there now resets the tab to the setting
  instead of only that view to 100%.
- **How the page applies it:** Monaco font size × zoom (unchanged), the diff editors' font size follows, and the preview pane
  applies CSS `zoom` to its *children* (not the scroll container), so the scroll container's geometry and the scroll-sync maths
  stay in one coordinate system. **Print, PDF, HTML export and Copy as Rich Text are not affected:** export builds its HTML from
  the document and the export stylesheet, which do not contain `views.css`; Playwright checks an export at zoom 3 contains no
  zoom. Print and PDF print that exported HTML in their own hidden WebView2.

### 2. Interface size

- **Setting `display.interfaceScale`**, 1.0..2.0 (Settings offers 100..200% in 25% steps; another value from a hand edit is
  listed too). Scales Folio's own windows: menus, toolbar, tabs, sidebar, status bar, banners, Find in Files, and the Settings,
  Welcome, Quick Open, command palette and message dialogs.
- **How:** a `ScaleTransform` as the `LayoutTransform` of each window's content (`InterfaceScaling`): layout and rendering at that
  size, vector text stays crisp (screenshots at 175% checked), UI Automation reports the scaled bounds and still finds every
  control (FlaUI test at 150%). Popups (submenus, context menus, tool tips) take the scale of the element they open from.
  Fixed-size dialogs also grow by the scale, limited to 95% of the work area; the main window keeps the size the user gave it.
  WebView2 child windows get the scaled bounds through the existing HwndHost path; their content does not scale with the
  interface (that is the content zoom) but the page's own bars (outline toggle and panel, What changed bar, diff bar, remote
  content bar) do, through `EditorSettings.interfaceScale` (CSS variable `--folio-ui-scale`).
- Rejected: a font-size/resource approach (Fluent styles hard-code many sizes; it would scale text but not padding, icons or
  hit targets); per-monitor DPI tricks (the OS DPI is not Folio's to change).

### 3. Windows text size

- **`display.followWindowsTextSize`**, default **true**: the effective interface scale is `display.interfaceScale ×` Windows'
  text scale factor (1.0..2.25), capped at 300% (`ZoomLevels.EffectiveInterfaceScale`). Off: the setting alone.
- It multiplies the **interface size only**, not the content zoom: Windows' setting is about UI text; documents have their own
  zoom and the setting is visible next to it. Folio's WebView2 pages are not scaled by Windows' text size either.
- **Reading it:** `UISettings.TextScaleFactor` (WinRT, IUISettings2) through `RoActivateInstance` and its vtable, so the app
  keeps the plain `net10.0-windows` target and needs no Windows SDK projection; fallback `HKCU\Software\Microsoft\Accessibility\
  TextScaleFactor` (percent). Re-read on `SystemEvents.UserPreferenceChanged` (WM_SETTINGCHANGE). The Settings window shows
  what is in effect ("Windows text size 125%: Folio's interface is drawn at 188%").

### 4. Settings window

A new **Accessibility** section (`Settings_Accessibility`) right after General: Content zoom (the existing `Setting_Zoom` field,
moved from Editor and renamed "Content zoom"), Interface size (`Setting_InterfaceScale`), "Also follow the Windows text size"
(`Setting_FollowWindowsTextSize`) and a summary line (`Setting_InterfaceScaleSummary`). Changes apply live (ADR 0161). The status
bar shows the tab's zoom when it is not 100% (`StatusZoom`); clicking it resets the zoom.

## Consequences

- `view.setZoom` and the two optional `EditorSettings` fields are additive (bridge v1 unchanged otherwise); older pages ignore
  them. Golden files cover them.
- The zoom ladder replaces ADR 0123's 0.1 steps (the Vitest test for 0.1 steps was replaced on purpose).
- Reported in `view.state` and corrected within one throttle period (200 ms): a `view.state` the page sent just before it applied a
  host `view.setZoom` briefly sets the old zoom on the tab; the page's next report sets it right.
- Not verified by an automated test: a live change of the Windows text size (changing it would change the user's system; the
  reader and the multiplication are tested with a fake and a read of the real value), and Ctrl+wheel in the isolated HTML view
  (UI tests never send real input; the reporting path is unit tested).

## Revisit

- Whether the owner wants a zoom per pane of Split after all, or a global "zoom all tabs" command.
- Whether Windows' text size should also scale document content by default.
