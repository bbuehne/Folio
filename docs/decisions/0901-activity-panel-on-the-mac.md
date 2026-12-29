# 0901. The Activity panel and Follow Changes on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28
- **Task:** folio-kgc.42

## Context

- The list of changed files and follow mode are shared code (ADR 0835). The Mac app had no view for them, so the commands were in no menu.
- On the Mac a tab that comes to the front gets the keyboard. That is right when the user chose the tab, and wrong when Follow Changes did:
  the user may be typing in a panel, in the command palette or in Settings.

## Decision

- **View > Activity (Control+Command+A) and Changes > Follow Changes.** The key is from the Mac's list of shortcuts (ADR 0871); Follow has none.
- **The panel is at the right of the document, between the comments and the problems.** `SidePanelLayoutPlanner` shares the width (ADR 0899), and F6
  includes it (ADR 0898). Follow is a button in words, "Follow Changes: On" or "Off".
- **Return or a double click opens a file, Command+Return shows its changes.** Each row also has the buttons. One click only chooses a row: the list
  changes its order whenever a program writes, so a click can meet another row than the user aimed at.
- **The chosen row is kept as a file, not as a place in the list.** The order stands still while a button is held down and for half a second after a click,
  so a double click stays on its row.
- **What a file that is not open cannot do is in its tooltip and VoiceOver hint,** not in a line of its own as on Windows: with many files that line
  is most of the list.
- **Follow Changes moves the keyboard only from text to text.** When the old tab's text had it, the new text gets it, because the old one is hidden.
  Anywhere else it stays. If that was the Comments panel, it stays in that panel, which now shows the other file's comments.
  `WindowViewModel.IsFollowSelecting` tells the shell who chose the tab. A page that loads later goes by the same answer, unless the user has chosen the text since.
- **A click on the tab in front takes the keyboard to its text.** Without that, a tab that Follow brought there could not be entered by its name.
- **The row of tabs scrolls to the tab in front.** A tab that Follow opened could be out of sight at the end of a full row.
- **Follow waits while the user reads.** One gesture recognizer over the document area sees the wheel and the trackpad, and `InputWatch` sees clicks and keys, whatever
  view is under them. So no script reads the scroll position of an HTML page once a second, as on Windows. Writing a comment counts as typing.

## Consequences

- A document that follow leaves while the user writes a comment keeps what was written; the tab has it when the user goes back.
- After three seconds without a key, follow also leaves a text or comment that the user is in the middle of. This is the rule of ADR 0835.
- Tried by hand on macOS with test copies: files created, changed, renamed and deleted from outside; the filter; the arrow keys, Return, Command+Return,
  Escape and Tab; click, double click and buttons with the list changing; Show Changes with and without a kept version; follow opening and switching with Folio in the
  background, while typing in the filter, in the command palette, in a comment and in Settings, and while an HTML page was scrolled.
  Also: the keyboard in the text while follow switched (what was typed next went into the new text); a second window in front, which stayed in front with the keyboard;
  both themes; a full row of tabs; F6; closing with Escape.
- **Not tried:** VoiceOver; a person's own mouse, trackpad and keyboard (the input came from a program); scrolling a PDF while follow is on; closing the
  folder with the panel open; a very narrow window; the limit of 1,000 files.
- **Control+Tab and Control+Shift+Tab did nothing on the Mac until now,** although ADR 0871, the menu and the guide have them: macOS keeps them for moving
  between controls. The menu items now ask for priority. Tried from Raw, from Rendered, from an HTML page and from the panel's filter; Tab still indents.
- The tests of `ActivityFeedViewModel` and `FollowModeViewModel` cover the shared logic, `ActivityFeedWindowTests` the new property, `MacListRulesTests` the rules for
  lists by reading the source, `MacUserGuideTests` the guide. No automated test covers the Mac views.

## Platforms

- **Logic:** one read-only property, `WindowViewModel.IsFollowSelecting`. Nothing changes on Windows.
- **Platform services:** none new.
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** it watches no folder that other programs write to, so it has no use for the panel.
- **Linux (later):** its shell draws the panel its own way and has to answer the same question about the keyboard.

## Alternatives considered

- **Open with one click, as in Find in Files:** the order of those results does not change under the pointer.
- **Never move the keyboard on a followed switch:** the keyboard would be in a hidden text, and typing would go nowhere or into a file that is not seen.
