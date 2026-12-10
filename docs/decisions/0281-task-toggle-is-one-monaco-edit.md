# 0281. A task toggle is one Monaco edit, verified against the buffer

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.12.

## Decision

- The click never leaves the page and adds no bridge message. `LivePreview` hands `{docId, version, offset, checked}` to `TaskToggler` (`editor/taskToggle.ts`), which edits the Monaco model with `executeEdits` between two `pushUndoStop` calls: one undo step, an ordinary `origin: "user"` content change that the session forwards as `doc.changed`. Core marks the document dirty like any edit; nothing is saved (ARCHITECTURE 4.2: every text mutation is applied in the Monaco model first).
- The edit replaces one character (the space or `x` between the brackets) by one character. EOLs, indentation, bullets, trailing blanks and every other character are untouched, so Core's byte-exact save (SPEC 5.3) writes the original file with that one byte changed.
- Before editing, in this order: the editor is not read-only; the session's document and page version are the ones the preview was rendered from (otherwise `stale-preview`); `planTaskToggle` (pure, `markdown/tasks.ts`) checks that the text at the offset is a marker, that the text from the line start to it is a list prefix (`>`, bullets, numbers), and that the marker's state is the state the preview showed. Any failure edits nothing.
- A refused toggle (other than read-only) discards what the preview shows and renders again from the buffer, so a stale or inconsistent preview repairs itself instead of guessing.
- The offset converts with `model.getPositionAt` (the same text and EOL the worker parsed), so CJK, emoji and surrogate pairs line up. No end-cursor state is passed to `executeEdits`: every cursor and selection stays where it was (Playwright types into four cursors after a toggle).

## Alternatives rejected

- A `doc.applyEdits`-style round trip through the host: the host would need a version race and the edit would not be a normal user edit with an undo step.
- Locating the marker by searching the line for `[ ]`: ambiguous for items with several brackets; the worker's offset is exact for the version shown.
