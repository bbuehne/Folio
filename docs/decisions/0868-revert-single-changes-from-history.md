# 0868. One change can be put back from an older version, at any time

- **Status:** Accepted (revisit)
- **Date:** 2026-12-22
- **Task:** folio-d64.5. Builds on ADR 0350, 0351 and 0354 (diff view), 0833 (local history), 0835 (Activity), 0120 (line endings).

## Context

A person who wants to keep most of an agent's rewrite and undo one part of it could do so only in the "What changed" diff, whose bar
lasts 30 seconds after an automatic reload. Local history keeps the earlier text for weeks, but Compare with current and Activity's
Show changes were read-only, and Restore puts a whole version back.

## Decision

- **One view.** The diff view gets a third kind, `history`. `diff.open` takes an optional `kind` (absent: `disk`; `reload` is refused with
  `bad_request`, since the page opens that view itself); `diff.state` reports it. The protocol version stays: both fields are optional. Left is the
  version with the host's caption, right the live buffer. The buttons read **Revert change** and **Revert all**, and their titles say which way the text
  goes. Keys, undo, recompute and read-only handling are those of the other kinds. The pane's accessible name now fits its kind.
- **Where it opens.** History: Compare with current (button, Enter). Activity: Show changes. New command `view.showWhatChanged`, **Show What Changed**
  (Changes menu, palette, no default shortcut): the version before the newest outside write against the buffer, with no time limit. Activity and
  the command share one lookup (`OutsideWrite`), and all three share one opener (`BufferComparison`). Comparing two stored versions stays read-only.
- **Read-only when the text is not certain.** The former read-only comparison is shown, with a short reason, when the tab cannot be edited or the version's
  text is a guess, has unreadable bytes or is not valid in the tab's encoding (`VersionReading`): reverting would put guessed or replacement
  characters into the buffer. It is also shown when only line endings or the encoding differ, because it can say so and there is no line to put back.
- **Characters the tab's encoding cannot hold** do not prevent the editable diff. A save refuses them, names them and writes nothing, as for pasted text.
- **Nothing to show** is said in the status bar, politely announced, never in a dialog. The text goes away when the document or what is shown changes.
- **One view at a time.** Showing any diff closes a version view, which would cover it. A version view closes a `history` diff; a disk or reload diff stays
  underneath and comes back (ADR 0833). Closing the History panel, Restore and Clear close a `history` diff too.
- **A revert is a user edit.** It never writes the file; saving has its usual check against the disk (ADR 0853).

Fixed at the cause on the way, for all kinds of diff:

- **Line endings.** Lines put back in the middle of a file are inserted before the line that follows, not at the end of the line above. The old
  place handed that line's own terminator to the last inserted line and gave the untouched line the document's dominant one.
- **1000 changes or more.** From 1000 edits in one call Monaco 0.58.0 makes one edit of the whole span (`pieceTreeTextBuffer.js`,
  `_reduceOperations`), which would rewrite the terminators between the changes. Edits go in calls of at most 500, still one undo step.
- **Word wrap on the left.** Monaco turns wrapping off on the left side while the diff has one column and does not turn it back on; the older text was
  cut off at the middle. Both diff views restore it (`diffWrap.ts`).
- **HTML and LaTeX tabs in Rendered mode** kept the editor page hidden, so a diff against the disk was invisible. They show it now while any diff is open.

## Consequences

- A line that is put back gets the document's dominant line ending, not the one it had in the older version: the page compares and sends lines
  without terminators. All other lines keep theirs. Restore is the way to get a version's own line endings.
- The comparison follows the buffer: an automatic reload recomputes it; after a revert the buffer has unsaved edits, so the next outside write shows the
  usual banner. The read-only comparison is a snapshot, as before.

## Platforms

- **Logic:** lookup, the editable-or-not decision and texts in ViewModels; the diff and its edits in the web layer; the shell has a menu item and a status text.
- **Platform services:** none new.
- **macOS:** same.
- **iOS companion (iPhone, iPad):** desktop only for now; a companion could show the comparison read-only.
- **Data and protocol:** no stored data; two optional bridge fields, OS-neutral.
- **Web layer:** no WebView2-specific API.
- **Linux (later):** same.

## Alternatives considered

- **A revert button in the read-only history diff:** a second editable diff with its own rules; the existing one already has undo, stale-answer waiting and keys.
- **Keeping the "What changed" bar longer:** it holds the text of one reload in the page only, and is lost with the page.
- **Asking which encoding is right, as Restore does:** a question before merely looking; Restore still offers it.
- **An error dialog when there is nothing to show:** too loud for an answer that is often "nothing yet".

## References

- SPEC 5.3, 5.4; ARCHITECTURE 6.3; tests `diffHistory.spec.ts`, `diffHunks.test.ts`, `RevertedChangeTests`, `ShowWhatChangedTests`.
