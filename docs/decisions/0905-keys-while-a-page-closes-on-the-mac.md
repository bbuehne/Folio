# 0905. Keys typed while a tab's earlier page closes (Mac)

- **Status:** Accepted
- **Date:** 2026-12-28

## Context

- A tab gets a new page when it is shown in another window, or shown again after its page was ended (at most eight pages are kept). The
  earlier page first hands over its last edits, which can take up to two seconds each for keys not yet entered and for the page's answer.
- Until then the tab has no page, and so no `EarlyKeys` view either (ADR 0885). Shown with the closing held up by hand: three letters typed
  after going back to such a tab were in no document (folio-kgc.45). Without that delay the gap is normally too short to see.
- Keys kept while a file is being opened (ADR 0887) were lost in the same gap, when that file's tab had to wait for its earlier page.

## Decision

- While the shown tab waits for its earlier page, the window holds an `EarlyKeys` view of its own. When the new page is there, the text
  goes in front of what that page has received by then, and the page enters it as typing.
- The text belongs to the tab that was shown when it was typed. When the user goes to another tab first, it is dropped. It never goes to
  the tab that was left or to the next one.
- The view takes the keyboard only when the text would: not when Follow Changes shows a tab while the user is in a panel (ADR 0901). When
  the user goes to a panel or the command palette during the wait, the view gives the keyboard up, and the page does not take it back.
- A new window shows its first tab before it has a view of the Mac's own. The held view is put in as soon as there is one.
- In the rendered view nobody types; held text is dropped there, as in ADR 0885.
- When the tab is closed during the wait, its held text is dropped, and Folio does not ask: the document never had it. The same goes for
  the window. This is the rule of ADR 0885 for a tab that is closed before its page is open.
- When the new page then fails to open the document, the text stays with that page: the reason is shown in its place, and a later try that
  works enters the text. It is dropped when the tab is closed. It is never given to another tab.
- Save during the wait saves the shown tab as Folio has it, without the held text. The text then makes the tab an unsaved change.
- Undo and Redo during the wait act on the held text only, as in any text box (ADR 0851), also when there is none. Paste adds to it.

## Tested

- **By hand, with the closing held up by a trial edit that is not in the code:** back to a tab whose page was closing, by a click on the
  tab and through the folder's list of files; the whole alphabet typed across the change of page, complete and in order; to another tab
  before the page was there (dropped, nothing in the other tab); the command palette opened during the wait (it kept the keyboard, the
  text typed before went to the tab, and after Escape the text had the keyboard); Follow Changes to such a tab with the cursor in the
  Activity panel's filter (neither the held view nor the page took the keyboard); a tab moved to a new window, with real key presses and
  Folio in front.
- **By hand in the same way, with real key presses:** Command+V between typed letters (all in order); Command+S (no file on disk changed, no
  letter typed); Command+Z with nothing typed and after a letter, with an unsaved change in the tab that was left (that change stayed, only
  the held letter went); Command+W after a letter (the letter was in no tab, and the next one typed went to the tab then in front).
- **Automatic:** `MacHeldKeysRulesTests` checks the source for these rules. No test presses keys in the Mac app.
- **Not tried:** an accent or an input method unfinished at the moment the page takes over; other shortcuts than the ones
  above; a page that fails to open its document after the wait (read in the code only); a click into the folder's list or another panel during the wait; a tab moved into a window that exists already.
- The trials were made before the Inbox panel (ADR 0903) was in the same build. Typing during the wait was not tried again with it.
- In a window in the background macOS delivers no letters to the held view of a new window. Only automation types there.

## Platforms

- **Logic:** none; which tab is shown is the view model's.
- **Platform services:** `FolioWindowPage` and `EarlyKeys` (Mac).
- **Windows:** unchanged. Its own loss of keys behind New File has another cause.
- **iOS companion (iPhone, iPad):** no tabs; not applicable.
- **Data and protocol:** nothing new.
- **Web layer:** unchanged.
- **Linux (later):** a shell that ends pages has the same gap and needs the same answer.

## Alternatives considered

- **Show the new page before the earlier one has handed over:** the new page would open the document without the last edits.
- **Keep the text for the tab when the user goes elsewhere:** it would appear later in a tab the user is not looking at.

## References

- ADR 0130 (eight pages), 0141 (a tab moves to another window), 0885, 0887, 0901, folio-kgc.45
