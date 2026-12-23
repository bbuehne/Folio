# 0879. A light high contrast theme, and pages that hear of every change of Windows' look

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-1zp
- **Amends:** [ADR 0124](0124-editor-render-state-themes-and-settings.md) (theme modes), [ADR 0270](0270-rendered-themes-and-the-folio-md-variable-contract.md), [ADR 0264](0264-shiki-engine-themes-and-limits.md), [ADR 0293](0293-mermaid-theme-from-folio-md-variables.md), [ADR 0303](0303-charts-theme-config-cache-and-errors.md), [ADR 0736](0736-explorer-preview-handler-out-of-process-local-server.md)

## Context

The pages had one high contrast theme: black with white text. Windows also has light contrast themes ("Desert"), and people make their
own. With one of those, Folio's window was light and the document in it black.

The pages were also told of a new theme only when Folio's light or dark theme changed. A contrast theme switched on or off, or another
accent colour, did not reach open documents while light or dark stayed the same.

## Decision

- **A fourth theme mode, `highContrastLight`,** in the bridge's `ThemeMode`, the Explorer preview's message and exported files.
  `highContrast` keeps its name and stays the dark one.
- **Who decides:** the host. A contrast theme is light when black text reads better than white on Windows' window colour (WCAG relative
  luminance, `Folio.Core/Theming/ContrastTheme`). This holds for custom themes; the names of Windows' own themes are not looked at.
- **Read from Windows directly** (`SystemParametersInfo`, `GetSysColor`): WPF's cached values may be older than the change message.
- **Palette:** white, black text and borders, dark blue links; text, accents and code colours reach 7:1. The editor uses Monaco's `hc-light`.
- **Code blocks** take the light theme's colours mixed with 30 % black, so a token carries no fourth colour.
- **Every change of Windows' look** makes the host compare the theme again (`ThemeService.SystemAppearanceChanged`). The pages hear of it
  only when mode, accent or reduced motion differ.
- The LaTeX PDF view, which has a light and a dark look, uses the light one with a light contrast theme.

## Consequences

- `contrastThemes.node.test.ts` reads the stylesheets and fails when a component styles one contrast theme and not the other, or when
  a reading colour is below 7:1. The axe checks run in the new theme too.
- The colours are Folio's, not those of the Windows theme. Windows' forced colours still apply on top in WebView2.
- Not checked: a real contrast theme (it is not switched on on the owner's PC), and Folio's own windows under one. They use WPF's Fluent theme.

## Platforms

- **Logic:** `ContrastTheme` in Core, without platform calls.
- **Platform services:** the two Windows reads, in the shell and in the Explorer preview.
- **macOS, iOS companion, Linux:** "Increase contrast" on macOS goes with a light or dark appearance; a port maps the pair to the two modes.
- **Data and protocol:** one more value of an existing enum; host and page ship together, so the protocol version stays 1.
- **Web layer:** `color-mix()`, in every current browser.

## Alternatives considered

- **A separate `contrast` flag beside light and dark:** every stylesheet and policy that knows `highContrast` would change.
- **Windows' own colours through CSS system colours:** they cannot reach Monaco, Mermaid or Vega, which need plain values.
- **Shiki's `github-light-high-contrast`:** a fourth theme for each token, for a similar result.

## References

- ADR 0071, 0815; folio-1zp, folio-8gx.2.
