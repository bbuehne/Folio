# 0890. Local history on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- Folio for Mac already kept the versions of every file it opened (ADR 0833), but nothing on the Mac showed or restored them.
- `HistoryPanelViewModel` holds everything the panel does. Only the view was missing.
- Found while testing: with a version or a comparison open, keys typed after the keyboard went from the list to the page were lost. The
  version's editor takes the focus when it opens, while the list has the keyboard. WebKit then tells it neither that it got the focus nor
  that it lost it, so the editor goes on believing it has the focus and ignores the next request.

## Decision

- **View, Local History** (Control+Command+H, with a check mark) shows the panel on the right of the text, for the tab in front. It has the
  same parts and words as on Windows. It is 300 points wide, and at most half of what the sidebar leaves.
- **The list is a native table**, as the folder sidebar is (ADR 0886). One selected version is shown in place of the text, two are compared.
  Shift and Command work with clicks, Shift also with the arrow keys. What they select is decided in `RowSelection`, which is portable.
- **Keys in the list:** Return compares with the current text, Escape closes the panel, Tab goes to the text or the version shown.
- **HTML:** while a version or a comparison is shown, the page with it is shown alone, as on Windows. This also holds for What Changed.
- **Keyboard:** when a version or a comparison is shown, the page gets the keyboard first, then the field lets go of the focus, and only
  then it gets the focus again. A click into the version does the same.

## Consequences

- Tested by hand on macOS with a test copy, in the background: the list with outside changes, one version, two versions, compare with
  current and with previous, restore, clear, a file whose name is excluded, switching tabs, HTML in the
  rendered view, typing after Tab and after Escape.
- **Not tested:** clicks with a real mouse (the test tool presses elements instead), so also Shift and Command with a click and the click
  into a version; Escape inside the version; a narrow window; dark appearance; VoiceOver.
- The note that history is off points to Settings, which the Mac does not have yet.
- F8 goes to the next change only when the version has the keyboard, as on Windows.
- `RowSelectionTests` covers the selection. No automated test covers the Mac views.

## Platforms

- **Logic:** `HistoryPanelViewModel` and `RowSelection`, portable.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** `RowSelection` serves an iPad with a keyboard.
- **Data and protocol:** nothing new.
- **Web layer:** unchanged.
- **Linux (later):** `RowSelection` serves a toolkit whose list does not select ranges itself.

## Alternatives considered

- **The table's own multiple selection:** it adds a row with every plain click, which is not how lists on a Mac work.
- **Remove the focus from the version when it opens:** its editor does not hear of that either, and stays in the same state.

## References

- ADR 0833 (local history), 0868 (comparisons), 0885 (keyboard), 0886 (sidebar), 0888 (menus)
