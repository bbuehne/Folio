# 0853. A save never destroys a version of the file that Folio did not see

- **Status:** Accepted (revisit); the undo rule is an owner decision (q68, 2026-12-21)
- **Date:** 2026-12-21
- **Task:** folio-yzu.1
- **Builds on:** [ADR 0031](0031-save-replace-strategy.md) (atomic save), [ADR 0160](0160-autosave-rules.md), [ADR 0341](0341-self-save-suppression.md),
  [ADR 0343](0343-per-document-change-state-machine.md), [ADR 0344](0344-reload-as-a-line-diff.md), [ADR 0833](0833-local-history.md), [ADR 0838](0838-per-tab-watch-mode.md)

## Context

ADR 0160 promised that an agent's rewrite of an open file is never overwritten silently. It was not true:

- Live and Monitored tabs relied on the change monitor's flag alone. It is late by the debounce (75 to 400 ms) or the poll (1 to 2 s on
  a share), and never comes when the watch could not start. Only Static looked at the file before writing (ADR 0838).
- The write replaced whatever was there and deleted the backup without looking at it. The monitor then saw Folio's own bytes, so
  local history never got the lost version either.
- An "unreadable" notice did not count as a change to ask about.
- A change event the monitor read before a save could be delivered after it, and reloaded a clean tab to text no longer on disk.
- A reload is one undo step (ADR 0344). Ctrl+Z past it, then save, replaced the other program's version without a word.

## Decision

**1. Every save looks at the file first, in every watch mode.** Right before writing, the file is read once and its hash compared with
what Folio last loaded or saved.

| The file | Manual save | Autosave |
| --- | --- | --- |
| Same bytes | writes | writes |
| Other bytes | asks ("File changed on disk"); the tab is marked | skips; the tab is marked |
| Cannot be read | asks ("Cannot check the file on disk") | skips; the tab is marked |
| Missing | recreates it, as before (Static asks, as before; so does a tab whose deletion was already noticed) | skips; the tab is marked |

Autosave used to recreate a file deleted moments before its event arrived; the grace period of ADR 0343 already forbade that, so the two
now agree. A read blocked for a moment (antivirus, a rename under way) is retried for about 0.15 s.

**2. The write checks what it displaces.** The accepted hashes (last loaded or saved, plus the one the user just agreed to replace) go into
the atomic write as a `SaveGuard`.

- *Replace path:* after `File.Replace` the displaced file is hashed. If it is not an accepted version it is copied, flushed, to
  `KeptVersions` in Folio's data folder before the backup is deleted. **Folio's version stays on disk**, and a message says that another program
  wrote at the same moment and where its version is. When local history records the file, the version goes there (before the saved one) and the
  copy is removed once history confirms it.
- *In-place path* (hard links, or a blocked replace): the old content is seen before anything is written, so **nothing is written**. The other
  version stays on disk; a manual save asks, autosave skips. The content is compared again after the backup copy is made.
- If the copy cannot be made, the backup file stays beside the document and the message names it. A stray file is better than a lost version.

*Why Folio's version stays after a replace.* Windows has no compare-and-swap on a path, so the clash is known only afterwards. Putting the
other version back needs a second replace with the same gap, which could displace a third version and would take back a save the user asked
for. Keeping the result of the last completed write is what any two programs saving at the same moment give; the difference is that
nothing is lost and the user is told.

**3. Late events are checked against the disk.** An event observed up to 2 s after Folio's last save or re-read may be older than it. Its
content is compared with the file before it is used, and dropped when the file has moved on (the monitor reports what is there now).
Comparing times or hash chains alone was rejected: clocks step, and a revert is not known to the monitor. If the file cannot be read the
event becomes an "unreadable" notice, never a reload. A page reload still running when a save completes is not retried with its old content.

**4. Undo past another program's change (q68).** Undo is unchanged. While the text is from before an outside change that Folio had loaded, a
manual save asks ("Save the older text?") and autosave waits, with the tab's "Differs from disk" mark. It ends when the user agrees once, on
redo, when the text equals the file's again, or on a newer reload.

- *Signal:* `doc.changed` already names the undo position (`altVersionId`, ADR 0120) and its origin. The host remembers at which page version a
  reload arrived; positions older than it, and anything typed on top of them, are "before". **No bridge change.** The page fix is that a
  line-ending switch keeps the name of its undo position.
- *Not text or hash comparison:* undo followed by typing gives a new text that equals neither version.
- A position the page cannot name counts as "before" if there was a reload: a needless question is better than a silent overwrite.
- "Revert change" and "Revert all" in What changed (ADR 0354) do not ask. That is consistent: those buttons name the outside change they take
  back, while Ctrl+Z does not say whose change it undoes.
- The state is saved with the session (`undidOutsideChange`, optional), so a restored unsaved buffer still asks.

**5. How each save path is protected**

| Path | Protection |
| --- | --- |
| Save, Ctrl+S; Save All; Save on closing a tab, a window or Folio | all call `DocumentTabViewModel.SaveAsync`: check and guard. Save All stops at a declined file, as before |
| Autosave | the same code, never asks |
| Encoding and line-ending changes | change the buffer only; saved by the paths above |
| Save As onto the tab's own file | check and guard |
| Save As over another file | the dialog asked; what is there right after it is what may be replaced, anything newer is kept. A free name is never replaced if a file appears there |
| Replace in Files, open tab | an edit of the buffer; saved by the paths above |
| Replace in Files and its Undo, files on disk | own check right before the write (ADR 0825), now also the guard; the summary row says where a displaced version is |

## Consequences

- One more read of the file per save, plus one of the displaced backup, both off the UI thread. For large files on a slow share a save takes
  noticeably longer; size and time stamps alone were not trusted for this.
- `KeptVersions` holds at most 100 files and 512 MiB, oldest removed first. It may hold files local history leaves out because they usually
  contain secrets: the alternative was to destroy the only copy. It is kept on uninstall like history.
- A save of a file another program holds locked now asks before it fails.
- Remaining gap: in the in-place path another program can still write between the last look and the overwrite (one memory compare). A
  program that replaces the file with POSIX rename semantics during an in-place write leaves Folio writing to the old file; the monitor
  then reports the new one.

## Platforms

- **Logic:** Core (`SaveGuard`, `KeptVersionStore`, `AtomicWriter`, `DocumentFile.ReadDiskVersionAsync`) and ViewModels (`OutsideChangeUndo`, the
  questions, the event check); the shell only creates the store.
- **Platform services:** plain file APIs. `File.Replace` with a backup name is available in .NET on all targets.
- **macOS:** the same rules. .NET's `File.Replace` is not one atomic step there, so the displaced file must be examined the same way; to verify in the port.
- **iOS companion:** desktop only (it does not write documents).
- **Data and protocol:** plain copies named by UTC time; one optional session field; no bridge change.
- **Web layer:** nothing browser-specific.
- **Linux (later):** as macOS.

## Alternatives considered

- **Lock the file during the save:** breaks other programs' atomic saves (ADR 0375) and does not stop a rename over it.
- **Put the other version back and fail the save:** see decision 2.
- **Take the reload off the undo stack:** the owner decided to keep undo as it is (q68).

## References

- SPEC 5.3, 5.4, 9.9; Beads folio-yzu.1; owner question q68.
