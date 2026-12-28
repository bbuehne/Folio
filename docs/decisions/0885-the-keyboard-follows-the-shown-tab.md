# 0885. The keyboard follows the shown tab

- **Status:** Accepted (revisit)
- **Date:** 2026-12-27

## Context

- Folio on Windows showed a new tab but left the keyboard where it was. A browser window that is only hidden keeps the system focus, so
  after New File (Ctrl+N) or a choice in Quick Open everything typed went into the document the user had left, now out of sight, and
  marked it as changed (folio-uli7). A click into the new tab ended it.
- Shown by a test with real key presses on the CI runner (runs 52202894728 and 52203755038): the text of three cases was in the old
  document, also after a pause of three seconds. No test covered it, because the other UI tests press no keys (ADR 0072, 0114).
- Folio for Mac moves the keyboard in the same step as the tab (folio-kgc.26).

## Decision

- When another tab is shown and an editor or rendered page of the window had the keyboard, the page of the shown tab gets it, in the
  same step. This holds for every reason a tab is shown: New File, opening, switching, closing a tab, and follow mode.
- The first tab of a window takes the keyboard when nothing else in the window has it.
- The folder tree, a tab header, a panel and the menu keep the keyboard. A window that is not active takes no focus (ADR 0114, 0714).
- A page that is still loading gets the keyboard again when its document is open, unless the user went elsewhere meanwhile. In Rendered
  the rendered view gets it, else the text.
- When the shown tab cannot take it (no tab is left, or a notice stands in its place), the window does. The hidden page never keeps it.

## Consequences

- Text goes where the user looks. One can type right after New File, without a click.
- Follow mode shows another file only while the user is not typing (ADR 0835). If it does, later keys go to the file on screen.
- **Not solved here:** keys typed before the new page can take them. Measured on the CI runner at about 25 keys a second: the first one to
  four still reach the old document, because its page has the keyboard until the shell has run the command, and about two are lost.
  Folio-uli7 stays open for that; it needs the bridge command that folio-kgc.26 adds.

## Platforms

- **Logic:** which region a tab gives the keyboard is the shell's; the page is told with `view.focusRegion` (ADR 0821).
- **Platform services:** system focus, in `EditorKeyboard` and `WindowEditorHost` (WPF).
- **macOS:** the same rule, built in `Folio.App.Maui`.
- **iOS companion (iPhone, iPad):** no tabs; not applicable.
- **Data and protocol:** nothing new.
- **Web layer:** unchanged.
- **Linux (later):** the shell must move the focus itself; do not rely on hiding a web view to take it away.

## Alternatives considered

- **Give the keyboard to the editor on every change of tabs:** arrow keys in the folder tree and on the tab headers would stop working
  after the first file.
- **Only for New File and Quick Open:** closing or switching a tab hides a page that has the keyboard in the same way.

## References

- SPEC 5.1, ADR 0136 (focus return), ADR 0821 (regions), folio-uli7, folio-kgc.26
