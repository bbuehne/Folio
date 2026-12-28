# 0896. Find in Files and Replace in Files on the Mac

- **Status:** Accepted (revisit)
- **Date:** 2026-12-28

## Context

- The search and the replace (ADR 0825) are in `Folio.Core` and `Folio.ViewModels`; their panel is WPF. Folio for Mac had neither.
- On the Mac, Undo in a text box of a panel went to the document: the Edit menu's items belong to Folio (ADR 0888).

## Decision

- **Edit > Find in Files** (Shift+Command+F) and **Edit > Replace in Files** (Shift+Command+H).
- **The panel takes the place of the folder's files** at the left, and is wider. The window has no room for a third column beside a split view.
  Closing it brings the files back; what was searched stays.
- **The Mac views decide nothing about files.** `FindInFilesViewModel` and `ReplaceInFilesViewModel` are used unchanged: the preview, what is
  skipped and why, open tabs, Undo, and links (a linked folder is not followed, a linked file is read and written, ADR 0500).
- **One flat list of rows, `SearchRows`,** in `Folio.ViewModels`: which files are open, what is selected, what each key does. The native table
  only draws it, so the behavior is tested without a Mac.
- **Undo and Redo go to the text box that has the keyboard,** else to the document (`MacTextInputEditing`).
- **Keys:** Tab and Shift+Tab go from box to box, Down from a box to the list, Return opens, Space ticks, Escape goes one step back and closes at
  the end. After the preview or the result, the keyboard returns to the Find box.
- **Every native list turns the system's keyboard scrolling off.** With it on, the arrow keys scrolled a list longer than its room and its
  selection stood still. The folder's files had this fault; the history, the shortcuts and the LaTeX problems have the same list and got
  the same line. `MacListRulesTests` checks each list.

## Consequences

- Tried by hand on macOS with a test copy, on a folder with UTF-8 with and without BOM, both kinds of UTF-16, Latin-1, LF, CRLF and mixed line
  endings, no last line ending, an executable file, a read-only file, two hard links, an extended attribute, a linked file and a linked folder:
  - **Replace:** nothing was written before Replace was pressed. Afterwards a comparison of the bytes showed only the ticked text changed. The
    mode, the extended attribute, the creation date and the hard link were kept.
  - **Skipped, with the reason:** a file changed after the preview, the read-only file, and the second name of the hard link (the first
    had just changed it).
  - **An open tab with unsaved text** was changed in the tab, the file was not.
  - **Undo Replace in Files** put back every byte, and left a file alone that had changed again, saying so.
  - **Undo in the Find box:** after a change in the document and one in the box, three times Undo emptied the box and did not touch the document;
    after Escape, one Undo took back the change in the document. Redo in the box too.
  - Also: arrow keys, End, folding, a match opened with Return, a faulty regular expression, a replacement with a group, Match Case,
    no folder open, dark theme. The folder's files with 72 rows: the arrow keys and End, before and after the correction.
    Up, Down and End after the correction in a history of 60 versions, the 71 shortcuts and 121 LaTeX problems.
- **Not tried:** a real mouse (double-click, a click on the arrow and the box of a row), VoiceOver, two windows, Escape during a long search or
  while a preview is made, a very large folder, a shared drive.
- `SearchRowsTests` covers the rows. No automated test covers the Mac views.

## Platforms

- **Logic:** the search, the replace and `SearchRows`, portable.
- **Platform services:** `ITextInputEditing` and the kept versions for Undo, as on Windows (ADR 0825, 0890).
- **macOS:** this record.
- **iOS companion (iPhone, iPad):** the list is UIKit; the panel would need the full width of a phone.
- **Data and protocol:** nothing new.
- **Web layer:** unchanged.
- **Linux (later):** `SearchRows` serves any toolkit that has a flat list.

## Alternatives considered

- **A window of its own:** the keyboard would move between windows (ADR 0886), and a match opens in the window behind.
- **The panel beside the folder's files:** too little is left for the text on a small screen.

## References

- SPEC 5.7, ADR 0500, 0825, 0886, 0888, 0890
