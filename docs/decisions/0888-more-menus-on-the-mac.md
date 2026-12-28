# 0888. Open Recent, Changes and conversions in the Mac's menus

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- Many commands of `Folio.ViewModels` worked on the Mac but were in no menu, and there is no command palette there yet.
- Some of them answer in the status bar ("nothing to show, because ..."), and the Mac's status line did not show those answers.
- Found while testing: after a change from the rendered view to the text, letters typed at once were lost. What had the keyboard was hidden,
  and only HTML documents gave it to the view shown instead.

## Decision

- **File, Open Recent:** the recent files, then the recent folders, by name as Mac menus do. Entries with the same name also say their
  folder (`RecentMenuTitles`). Clear Menu empties both lists, except pinned entries; it touches no file.
- **Changes**, as on Windows: watch mode, Hold Updates, Follow End, the change marks, Show What Changed. The watch modes moved here from View.
- **File:** Reopen with Encoding, Save with Encoding. **Edit:** Copy as Rich Text, Format Markdown Table, line endings.
  **Tab:** Merge All Windows.
- **Check marks** show the view, the watch mode, Hold Updates and Follow End of the tab in front.
- **Status line:** also the answer of Show What Changed, the line and column of the caret, and the number of change marks.
- **After a change of view the keyboard goes to the view shown**, for every format, unless the user is in the sidebar or a panel.
- **Not in a menu until it works on the Mac:** the user guide (it describes Windows keys and windows; since then: ADR 0895), Keyboard Shortcuts (since then: ADR
  0893), history (since then: ADR 0890), settings (since then: ADR 0891), export and printing (since then: ADR 0892), changes since the last commit (it needs git status).

## Consequences

- The whole menu bar is built again when a recent list changes. UIKit has no smaller step for a menu with other items.
- Tested by hand on macOS with a test copy: every new item except those below; typing after a change of view with and without the fix.
- **Not tested:** how the check marks look, a pinned entry, a recent folder that no longer exists, the watch modes, Follow End and
  Previous Change as menu items, Copy as Rich Text from the menu with a selection, VoiceOver.
- **Not settled:** in the test, with Folio in the background, Merge All Windows merged into the older window, not into the one in front.
  Whether it does so when the user works in Folio is open.
- `RecentMenuTitlesTests` covers the titles. No automated test covers the Mac views.

## Platforms

- **Logic:** the commands and `RecentMenuTitles`, portable.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** `RecentMenuTitles` would serve a list there; there is no menu bar on an iPhone.
- **Data and protocol:** nothing new.
- **Web layer:** unchanged.
- **Linux (later):** `RecentMenuTitles` serves any menu that shows names.

## Alternatives considered

- **Paths as titles, as on Windows:** long, and unusual on the Mac.
- **The system's own Open Recent:** it keeps a list of its own, beside the one Folio already has.
- **Give the page the keyboard from the page's side:** the page does not know whether the user is in a view of the Mac's own.

## References

- ADR 0220, 0221 (encoding, line endings), 0834 (change marks), 0846 (follow end), 0868 (Show What Changed), 0872 (hold), 0885, 0886
