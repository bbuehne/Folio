# 0071. WPF Fluent theme (ThemeMode) without Mica, and how IThemeService resolves the theme

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC asks for light/dark following Windows with a settings override, the Windows accent colour, high contrast and
reduced motion. .NET 9+ WPF ships the Fluent theme (`Application.ThemeMode`, still marked experimental: WPF0001),
which provides light/dark/high-contrast control styles and the system accent colour. Alternatives were hand-written
light/dark resource dictionaries (a lot of control templates to own) or a third-party theme library (a new
dependency and licence review).

## Decision

- Use the built-in Fluent theme. `App.xaml` sets no theme; `ThemeService.ApplyToApplication` sets
  `Application.Current.ThemeMode` to `Light` or `Dark` explicitly, so the settings override wins over Windows.
  `WPF0001` is suppressed in `Folio.App.Wpf.csproj` only.
- Disable the Mica window backdrop (`Switch.System.Windows.Appearance.DisableFluentThemeWindowBackdrop`, a runtime
  config switch). With Mica the window background is drawn by DWM and is transparent to `PrintWindow`, which makes
  screenshots (Folio.Snap, UI tests) unreliable; a solid `ApplicationBackgroundBrush` is used instead.
- Shell XAML uses only Fluent resource keys (`ApplicationBackgroundBrush`, `TextFillColor*Brush`,
  `SolidBackgroundFillColor*Brush`, `SystemFillColorCautionBackgroundBrush`, `AccentButtonStyle`, ...) through
  `DynamicResource`, so a live theme switch restyles everything. At startup the shell logs any of these keys that
  is missing (`App.ReportMissingThemeResources`) so a WPF update that renames them is visible in the log.
- `IThemeService` (`ThemeService`): settings `theme` = `light`/`dark` wins; `system` reads
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` (read only; missing value =
  light). It re-evaluates on `SettingsStore.Changed` (theme changed) and `SystemEvents.UserPreferenceChanged`
  (Windows switches light/dark or accent). High contrast and accent colour are applied by Fluent itself.
- Reduced motion: `ThemeService.ReduceMotion` reads `SystemParameters.ClientAreaAnimation`. The shell has no
  animations of its own yet; the value is for the web layer once WebView2 is hosted.

## Consequences

- Live light/dark switching via settings.json is covered by a UI test (state through UIA `ItemStatus` plus pixel
  luminance through `PrintWindow`).
- Not verified by a test: high contrast rendering and accent colour changes. Checked by eye only for light and dark.
- Revisit if WPF0001 APIs change shape, or if Mica is wanted later (Folio.Snap would then need a DWM-aware capture).

## Addendum 2026-12-23: opaque grey text in the light theme (folio-n6bs)

The light theme's grey text is see-through black (`#9E000000`, `#72000000`). On paper secondary text has a contrast of about 6:1. In the
pictures of the windows it measured 3.15:1, because WPF draws see-through black text on the screen lighter than its colour. Drawn into a
bitmap by software it comes out right, so a test that renders off screen does not see it.

`ThemeService` puts two opaque colours into the application's own resources while the theme is light (`LightThemeText`); those are found
before the theme's. They are taken out for the dark theme, where the same effect makes text brighter, and while a Windows contrast theme
is on. A unit test holds them at 4.5:1 or more on the darkest light background of the shell.

**Platforms:** WPF only. Another shell has its own theme and should measure its grey text on the screen too.
