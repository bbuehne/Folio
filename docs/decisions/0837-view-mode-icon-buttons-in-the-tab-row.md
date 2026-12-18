# 0837. View-mode switcher: ghost icon buttons at the right end of the tab row

- **Status:** Accepted (2026-12-18; owner choice q46, option D)
- **Date:** 2026-12-18
- **Tasks:** folio-fqz
- **Builds on:** [ADR 0170](0170-view-modes-raw-rendered-split.md) (the Raw / Rendered / Split strip and `ModeToggleButton`), [ADR 0183](0183-selected-tab-style.md) (tab style),
  [ADR 0071](0071-wpf-fluent-theme-and-theme-service.md) (theme brushes only)

## Context

The Raw / Rendered / Split switcher was a full-width strip of three text toggle buttons above the tab row. It cost a row of vertical space
in every window to show three labels. The owner chose option D of q46: three ghost icon buttons at the right end of the tab row, VS Code
style, and left a fourth mode possible later.

## Decision

- **Where.** The strip is gone. The same `Region` (UIA Pane `ViewToolbar`, name "View mode") is now a right-aligned, top-aligned overlay in the grid cell
  that holds the tab control (`Panel.ZIndex="1"`). It comes first in the element tree, so Tab reaches the buttons where it reached the strip before (before
  the tabs). It is not an F6 region (the view toolbar never was: `MainWindow.ShellRegionOf` and `FocusRegions` do not know it), so F6 order and
  `FocusRegionsTests` are unchanged.
- **Room for the tabs.** `DocumentTabControl.HeaderEndInset` (a new dependency property) adds to the right margin of the template's tab panel, found in the
  visual tree after the template is applied. MainWindow binds it to the toolbar's `ActualWidth`, so tabs wrap before they reach the buttons, and a
  fourth button is one more element in the StackPanel with no other change.
- **Look.** `ModeIconButtonStyle` (Themes/Shell.xaml): 28 px square, 2 px gap, ghost (transparent). Hover: `SubtleFillColorSecondaryBrush`; the active mode
  (`IsChecked`): `SubtleFillColorTertiaryBrush` plus a 2 px `AccentFillColorDefaultBrush` underline (the underline is what keeps the active mode visible
  in high contrast, where the subtle fills are transparent); pressed: tertiary fill; keyboard focus: a 2 px `TextFillColorPrimaryBrush` outline; disabled:
  40 % opacity. Foreground secondary, primary on hover and when active. Only Fluent theme brushes, so light, dark and high contrast follow.
- **Glyphs** (font `Segoe Fluent Icons, Segoe MDL2 Assets`, the shell's `IconFont`, 16 px; all three exist in both fonts, checked by rendering):

  | Mode | Code point | Glyph |
  |---|---|---|
  | Raw | U+E943 | curly braces `{ }` ("Code"). There is no `</>` glyph in either font; the braces are the font's own code icon. |
  | Rendered | U+E7B3 | eye (RedEye) |
  | Split | U+F57C | two side-by-side panes |

- **Behaviour is unchanged.** Still `ModeToggleButton`: `IsChecked` is set only by the binding to the active tab's `ViewMode`; a click, Space/Enter or the UIA
  Toggle pattern runs the registry command; choosing the active mode again sets the same mode (nothing changes). A mode the format lacks is disabled through
  the command's `CanExecute`, as before (a text file: only Raw enabled). Names, tooltips and the accelerator key come from the command like every toolbar
  button (`ToolbarButtonWiring`, moved out of `MainWindow` so a test can use it): UIA name "Raw View" / "Rendered View" / "Split View" (the command names; what the
  old buttons exposed too), tooltip "Raw View (Ctrl+1)" etc., automation ids `Toolbar_view.raw`, `Toolbar_view.rendered`, `Toolbar_view.split`, unchanged, so the
  UI tests that look them up work as before. The View menu items are unchanged.
- Nothing else lived in the old strip.

## Addendum (folio-fnl): focus order

The toolbar was first in the element tree, so Tab and UI Automation reached the buttons before the tabs although they are drawn right of them (WCAG 2.4.3). `DocumentTabControl.HeaderEnd` now holds the toolbar and the control inserts it into its template's grid right after the header panel (drawn over by ZIndex as before): tab headers, the buttons, then the document. No TabIndex (it cannot interleave with the template's scopes); a sibling of the tab control can only be before or after both headers and document.

### Platforms

Windows only (WPF element order). A port rebuilds this with its toolkit's focus-order rules; the requirement is tabs before the mode buttons, matching the visual order.

## Consequences

- The document gains the strip's height.
- A very long tab row now wraps one tab sooner than before (the inset is the buttons' width, about 100 DIPs).
- The fixed `Segoe` font means a computer without both fonts shows empty boxes; Segoe MDL2 Assets ships with Windows 10 and later, so this is the same as the other icon buttons.
