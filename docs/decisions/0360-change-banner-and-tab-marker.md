# 0360. The change banner and the tab marker

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.5

## Context

ADR 0348 gave each tab an `ExternalChangeViewModel` (notice, kind, message, detail, commands, `IsMarked`) but no XAML.
SPEC 5.4 asks for a non-modal banner for the shown tab and a marker on background tabs.

## Decision

- **One `ExternalChangeBanner` user control** (`Folio.App.Wpf/Controls`), placed first in the tab content template, above
  the read-only banner and the editor, with `DataContext="{Binding ExternalChange}"`. The tab control reuses one content
  tree and rebinds it on a tab switch, so the banner always shows the selected tab's notice. Its Visibility follows
  `HasNotice` (set in code: a root element cannot see its own resources). The control carries its own converters, so it loads
  without the application's resource dictionary.
- **Buttons are exactly the notice's actions**, by an `OffersActionConverter` over `Notice.Actions`, not by the command's
  enabled state: an enabled-based rule would make Reload vanish while its confirmation dialog disables the window, or while
  its own async command runs. The commands still supply enabled state and execution. "Show changes" reads "Show diff" for
  `Diverged` (SPEC 5.4). A clean `ChangedOnDisk` notice also offers Keep mine, because Core's notice does (not only Reload and
  Show changes).
- **Kinds differ by icon, wording and colour**, never colour alone: info (attention) for changed on disk and line endings
  only, caution for diverged, critical for deleted and unreadable. Every colour is a Fluent theme brush
  (`SystemFillColor*`), so light, dark and high contrast follow the theme. The brushes are listed in
  `ExternalChangeBanner.ThemeResourceKeys`, checked at startup with the other theme keys and in tests against Fluent.Light,
  Fluent.Dark and Fluent.HC.
- **Accessibility:** the bar is a named Pane (`ExternalChangeBanner`, Name = the message, HelpText = the detail), a UIA live
  region (Polite); a new notice raises `LiveRegionChanged` after the bindings updated. Buttons have AutomationIds
  `ExternalChange_Reload`, `_ShowChanges`, `_KeepMine`, `_KeepOpen`, `_Close`, `_Dismiss`, access keys (R, S, K, O, C) and
  tooltips. Tab stops follow the visual order: the bar's buttons come before the editor. The bar never moves focus (no
  `Focus()` call; it is only made visible), keeping the owner's no-focus-steal rule inside the window too.
- **Tab marker:** a new `ChangedOnDiskMarker` (info glyph, accent colour; Name "Changed on disk", HelpText and tooltip =
  the message) bound to `ExternalChange.IsMarked`, distinct from the dirty dot. It is shown on every tab with a notice, the
  shown one included. The earlier `ExternallyChangedMarker` (kept version differs from disk, `IsExternallyChanged`) stays as
  a separate marker and is renamed "Differs from disk", because both used to say "Changed on disk".
- **Dialog ownership:** dialogs are owned by `WindowManager.MostRecentWindow`. A click on a banner button marks its window
  as the most recent before the command runs (a Click handler on `MainWindow`; Click is raised before the command executes),
  so the Reload confirmation is modal over the window whose banner was used even if another window was active last.

## Consequences

- Covered by `ExternalChangeBannerTests` in `Folio.App.Wpf.Tests` (theme keys per Fluent theme, converters, button set,
  automation peer, Keep mine and Dismiss through the real service) and by five FlaUI tests in `Folio.UiTests`.
- Not verified: a screen reader announcing the live region (only that the property is set); high contrast with a real
  high-contrast system theme (the test renders with Fluent.HC loaded on a normal desktop, which shows light colours); Tab
  order by real keyboard input (ADR 0072 forbids it in UI tests).
- The accent button style is not used for a primary action: an explicit button Style cannot be switched by kind without losing
  the theme's own style. Revisit with a templated button if a primary action should stand out.
