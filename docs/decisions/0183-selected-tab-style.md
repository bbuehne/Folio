# 0183. The shell draws the document tab: accent bar, fill and primary text when selected

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

The Fluent theme's `TabItem` barely distinguished the selected tab in light mode (m1 `three-tabs-light.png`).

## Decision

`DocumentTabItemStyle` (Themes/Shell.xaml, set as `ItemContainerStyle` of the tab host) replaces the template: selected =
3 px accent bar on top, `SolidBackgroundFillColorBase` fill, primary text; others = secondary text, no fill; hover =
subtle fill. Only Fluent brushes, so dark, accent colour and high contrast follow the theme. No font-weight change (it
would resize the tab). Unit test: the bar shows only on the selected tab. Checked by eye in light and dark with Folio.Snap;
high contrast was not checked visually.

## References

- ADR 0071; Beads folio-72m.21
