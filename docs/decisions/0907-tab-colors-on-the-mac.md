# 0907. Tab colors on the Mac: a stripe below the tab, one panel with every color by name

- **Status:** Accepted
- **Date:** 2026-12-29
- **Task:** folio-kgc.48
- **Builds on:** [ADR 0823](0823-tab-colors.md) (the rules, the palette, the colors by repository), [ADR 0893](0893-command-palette-on-the-mac.md) (panels in the window)

## Context

- Which color a tab has, where it is kept and what the dialog does are shared code already (ADR 0823). The Mac had no store attached, drew
  no color and had no dialog.
- The dialog of Windows shows one of two sets of eight colors as squares without names; the second set is behind Alt or a button.

## Decision

- **The stripe** is 4 points high, below the tab, on the ground of the window. The palette is made for that ground (at least 4:1 in both
  themes); on the blue of the chosen tab some colors would have less. Its place is kept free on tabs without a color, so the text does not
  move when a tab gets one.
- **In words too:** VoiceOver says "readme.md, tab, color Blue". The tooltip has the color and where it comes from.
- **The panel** opens from **Tab > Tab Color**, from the command palette, and by a right click on a tab, also on one that is not in front. It
  lies in the window that has the tab, like Go to File and the command palette, and closes in the same ways.
- **Every color has its name beside it, and both sets are shown together.** Nobody has to tell sixteen squares apart, and there is no key to
  hold. The levels of the path are lines under each other, not a path in one line: long paths stay readable.
- **Keys:** Up and Down choose the place, Left and Right the color, Return applies, Escape closes. Up from the first line shows the higher
  folders. Choosing another place takes up the color set there, as on Windows, so the place comes first; the line at the foot says it in
  that order.
- **The setting** "Color tabs by repository automatically" is on the Appearance page.
- **"/" is a folder:** the name for screen readers called the first level of every path a drive.
- `OverlayPanel` has what Go to File, the command palette and Tab Color share: the box, its edge, and the ways to close.

## Tested

- **Automated:** the rules, the store, the model behind the panel and the colors by repository have the shared tests of ADR 0823. New:
  `MacTabColorRulesTests` (every color has 4:1 on the ground the stripe is drawn on; the words; tabs are drawn again when only a color
  changed), and the name of "/".
- **By hand (macOS 27.2.1):** a color on a folder, on one file, on an untitled tab and on a repository; two repositories with automatic
  colors; light and dark; keys and mouse; the right-click menu on the chosen tab, on another one, and on a tab of a window behind another
  (the panel was in that window and had the keys), and none on the empty part of the row; the tooltip; Escape, a click beside the panel,
  and a file opened from outside while it was open; typing afterwards; the smallest window; the set colors after a restart. Go to File and
  the command palette use the reorganized code: Go to File was opened and closed, the palette was searched and used to run Tab Color.
- **Not tried:** VoiceOver (its words were read from the accessibility tree); Increase Contrast and Differentiate Without Color.

## Platforms

- **Logic:** shared, in Core and ViewModels; only the name of "/" changed there.
- **Platform services:** the store is attached and written at the end by `MacShell`.
- **Mac view:** `TabColorPanel`, `TabMenu`, `TabColorPaint`, the stripe in `FolioWindowPage`.
- **Windows:** unchanged. "Drive" stays the name of a drive or a share.
- **iOS companion (iPhone, iPad):** no tabs; not applicable.
- **Data and protocol:** the same `tab-colors.json` in Folio's data folder; the session's color of untitled tabs is the shared one.
- **Web layer:** unchanged.
- **Linux (later):** "/" is named right there too.

## Alternatives considered

- **Fill the whole tab with the color:** the chosen tab is shown by its fill, and black or white text is not readable on every color.
- **The system's color picker:** colors that nobody checked for contrast, without names; ADR 0823 left it out for Windows too.
- **The two sets of Windows:** they save room the Mac's panel has.

## References

- ADR 0823, 0886, 0893, folio-kgc.48
