# 0825. Replace in Files: preview first, byte-exact writes, stale refusal, undo until Folio closes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-14
- **Task:** folio-5al
- **Builds on:** [ADR 0501](0501-find-in-files-defaults-and-limits.md) to [ADR 0508](0508-find-in-files-skipped-folders-stay-a-constant.md)
  (Find in Files), [ADR 0016](0016-non-round-trip-files-read-only.md) (files that do not round-trip are read-only),
  [ADR 0031](0031-save-replace-strategy.md) (atomic save), [ADR 0180](0180-read-only-attribute-is-file-state.md) (the read-only
  attribute), [ADR 0375](0375-reads-and-other-programs-replace-renames.md) (short read handles),
  [ADR 0340](0340-file-change-monitor-design.md) (the change monitor), [ADR 0510](0510-host-edits-converge-and-rebase.md) to
  [ADR 0512](0512-host-edit-inventory.md) (host edits through the page), [ADR 0824](0824-find-and-replace-in-the-open-document.md)
  (Find and Replace in one document)

## Context

Owner decision q34 (2026-12-14): Replace in Files, "Yes, after in-document find and replace." Folio's first job is to be a
safe window onto files that agents are rewriting (SPEC 1, 5.3, 9.9). A replace across a folder writes files the user is not
looking at, possibly while an agent writes them too, so it is treated like the exact-preservation I/O: nothing is written
unseen, only the matched bytes change, a file that changed is never overwritten, and the user can go back.

## Decision

### Where it lives

- The Find in Files panel gets a **Replace** toggle and box (bound to `FindInFilesViewModel.IsReplaceVisible` / `ReplaceText`)
  and a **Replace...** button. The command `search.replaceInFiles` ("Replace in Files", Ctrl+Shift+H, Search category) is in
  the Edit menu after Find in Files and in the Command Palette; it opens the panel with the Replace box and seeds the query
  as Find in Files does (ADR 0504).
- The replace works on the **current search results** with the panel's options (case, whole word, regular expression,
  include and exclude). Replace... is enabled only when the last search completed and no newer search is pending
  (`CanPreviewReplace`), so the preview never mixes two queries. Editing the query, starting a search or closing the panel
  ends a preview or summary.
- Logic: Core (`ReplacePlanner`, `ReplaceInFilesApplier`, `ReplaceUndoStore`, `TextSearcher.FindReplacements`); ViewModels
  (`ReplaceInFilesViewModel`, the preview rows, `DocumentTabViewModel.ApplyReplaceInFilesAsync`); the WPF panel only renders
  and forwards.

### Preview first, always

- **Replace...** plans every result file on the thread pool (up to 4 at a time) and shows the preview; it writes nothing.
  Planning shows "Preparing the preview... N of M files" and can be cancelled.
- Each file is a row with a check box, its folder, a "ticked / total" badge and, when it cannot be replaced, the reason in
  the caution colour (unticked, disabled). Each match is a row with a check box, its line, and the line with the matched text
  struck through and the replacement highlighted. Everything that can be replaced is ticked. The file box is three-state.
  The totals read "12 replacements in 4 files" and update as boxes change.
- Matching is Find in Files' own (`TextSearcher`, .NET `Regex` with `CultureInvariant`, the whole-word wrapper, the 1 s match
  timeout of ADR 0501). With a regular expression the replacement is expanded with .NET substitution semantics through
  `Match.Result`: `$1`, `${name}`, `$$`, `$&`. Patterns without `\n`/`\r` match line by line (as the search does), so `` $` ``,
  `$'` and `$_` refer to the line. Literal search inserts the replacement as typed (no `$` expansion). A timeout leaves the
  file out ("The regular expression timed out in this file ... nothing in it was changed"). At most 10,000 replacements per file (`MaxEditsPerFile`), beyond
  which the file is left out ("narrow the search").
- Planning re-reads the file and compares its SHA-256 with the one the search saw (`FileSearchResult.ContentSha256`, new). A
  different hash shows the file as **"Changed since the search: search again."** and leaves it out.

- **Links (2026-12-28, folio-sjq7):** a file link in the folder is searched (ADR 0500), and a write goes to the file it leads to. When
  that file is outside the open folder, its row says where it is and starts unticked, and the line above the list counts such files.
  The user can tick it. A link to a file inside the folder is an ordinary row. A file open in a tab is not written, so it has no such
  note. Not covered: a link whose target path goes through a folder link is judged by that path on macOS and Linux.

### Applying

- **Open tabs** are planned on the tab's text (`TextDocument` snapshot), never on the disk bytes. Replace makes the ticked
  replacements one `doc.applyEdits` batch with the new reason `replaceInFiles` (bridge enum, additive: ARCHITECTURE 6.3), sent
  through `BridgeSession.ReplaceThroughPageAsync` like Revert (ADR 0511): Monaco applies it with `pushEditOperations` between
  undo stops, so it is **one undo step** and Ctrl+Z in the tab undoes it; Core takes the change from the page's echo. The tab
  becomes dirty; nothing is written to disk. A tab edited after the preview (Core's document is no longer the planned
  snapshot) is skipped, and a keystroke racing the batch wins (`PageEditOutcome.Overtaken`, "your edit was kept"). A
  read-only tab is not changed.
- **Files not open** go through `ReplaceInFilesApplier.Apply`, one file at a time on the thread pool:
  1. The file is read again (short handle, ADR 0375) and its fingerprint (SHA-256, length, last-write time) compared with
     the plan's. Any difference, including the same bytes with a new time, is **refused** as "Changed since the search".
  2. The read-only attribute is checked (ADR 0180; never cleared). The bytes are decoded strictly and must decode to the same
     encoding the plan saw.
  3. **Splice:** the new bytes are the original bytes with only the ticked matched ranges replaced. For each match the
     original bytes must equal the strict encoding of the matched text (otherwise the file is skipped), and the replacement is
     encoded strictly in the file's encoding (a character the encoding cannot hold skips the file: "cannot represent").
     The BOM, every line ending, the trailing-newline state and every byte outside the matches are copied, not re-encoded.
     The result is decoded strictly and compared with the expected text as a last check.
  4. The original bytes are kept for undo (below), the file is read once more and compared again, then written with
     `AtomicWriter.Write` (ADR 0031: temp file in the same folder, `File.Replace`).
- **Skipped and said why:** changed since the search, read-only (ADR 0180), not round-trippable (ADR 0016), binary, larger
  than Find in Files' limit (ADR 0501), unreadable or access denied, pattern timeout, too many matches. A failing write is
  **Failed** with the reason. One file's failure never stops the others.
- The **summary** lists every file: Changed (count; "in the open tab, not saved yet; Ctrl+Z in the tab undoes it" for tabs),
  Skipped (reason) or Failed (reason), and a sentence such as "Replaced 12 matches in 4 files. 1 file skipped." that is a
  live region. Each row opens the file on Enter or double click. Writing cannot be cancelled once it starts (each file is
  atomic; stopping half way would leave a mixed state that is harder to understand than a finished one).

### Safety net: Undo Replace in Files

- Before a file not open is written, its original bytes are written to
  `<data>/Cache/ReplaceInFiles/<pid>-<guid>/<n>.original` (`AtomicFile.CreateFlushed`) with its path and the SHA-256 of the
  bytes Folio wrote. **Undo Replace in Files** (in the summary) restores a file only if its current SHA-256 still equals what
  Folio wrote, and only after checking the kept copy's hash; it writes with `AtomicWriter`. Files changed since are left as
  they are and named ("1 file changed after the replace and was left as it is").
- **Limits (documented, accepted):**
  - One level per window's panel: the next replace that changes something releases the previous run's copies (see the
    addendum of 2026-12-21). Undo works once.
  - The copies live until Folio closes (the store is disposed with the primary shell). A run left by a Folio that crashed
    is deleted at the next start when its process id is no longer running; nothing is restored automatically.
  - Open tabs are not part of Undo Replace in Files: their change is an ordinary edit, undone with Ctrl+Z in the tab or by
    closing without saving.
  - A file deleted or replaced by an agent after the replace is "changed since" and is not restored.
  - The copies are plain files in Folio's cache folder, readable by the same user, like the hot-exit backups.

### What is not guaranteed (the remaining race)

Windows has no compare-and-swap on a path. Between the last re-read (step 4) and `File.Replace`, another program can still
write the file, and that write would be replaced. The window is the time of one atomic write (milliseconds); the hash
checks before and after keeping the undo copy make it as small as the platform allows, and the undo copy holds the bytes
Folio saw, not the other program's. The change monitor then reports Folio's own write as usual. This is the same window
Save has (ADR 0031) and is accepted on the same terms.

### Other behaviour

- Line breaks in a replacement (a regex `\n` expansion is not possible: replacements are literal text plus substitutions; a
  pasted line break is) are written as typed on disk; in an open tab Monaco's model normalises them to the tab's line ending.
- A file opened in a tab after the preview is still written on disk if its tab is clean and shows exactly the planned bytes
  (the change monitor then reloads the clean tab, SPEC 5.4); if the tab has edits it is skipped.
- Accessibility: the preview is a tree the keyboard moves through (arrows, Space ticks the selected row, Enter opens a match);
  check boxes are named "a.md, line 3: old line becomes new line" and file rows "a.md, 2 replacements, open in a tab"; the
  totals are a polite live region, the summary and errors assertive. After Replace... the first file row takes the keyboard,
  after Replace the first summary row does.

## Consequences

- Proven by tests (copies of `fixtures/encoding/` in temp folders): every encoding fixture (UTF-8 with and without BOM,
  UTF-16 LE/BE, mixed CRLF/LF, no trailing newline, Windows-1252, ...) changes only inside the matched byte ranges, checked
  against an independent `Encoding` oracle; unticked matches stay byte for byte; regex groups; a file changed after the
  search, between plan and apply, or touched with the same bytes is refused; read-only skipped early and late; a locked file
  fails while the others are written; Undo restores exact bytes and refuses a file changed since. ViewModels: preview,
  ticking, tabs edited as one batch with reason `replaceInFiles` through the scripted page (a racing keystroke wins), the
  summary, Undo, the command. FlaUI: menu item, preview, untick, write, Undo, byte for byte.
- The bridge gains an enum value; the page treats every reason other than `reload` alike, so no page change was needed.

## Revisit

- Multi-level undo or a history of replaces, if users ask.
- Undo for open tabs from the summary (today Ctrl+Z per tab).
- A wider preview (a resizable panel or a diff editor) if long lines prove hard to judge in the narrow panel: today the row
  keeps only the last words before the change and the right side is clipped.

## Addendum 2026-12-21: undo belongs to the latest replace (folio-927.3)

A replace that changed only open tabs left the copies of an older replace in place, and the summary offered that older undo as
if it were its own. The rule is now:

- **The latest replace is the last one that changed something**, on disk or in a tab. Its first change ends the undo of the
  replace before it. If it wrote files, Undo Replace in Files restores those; if it changed only open tabs, the button is not
  shown, and each row of the summary says that Ctrl+Z in the tab undoes the change.
- **A replace that changed nothing** (every file skipped, failed or refused, a preview that was cancelled, a query that is not
  valid) does not discard an undo that is still valid. The earlier run's copies are released only after the new replace has
  made a change, no longer before it starts. In the summary of such a replace the button reads **"Undo previous Replace in
  Files"** and its tooltip says that this replace changed nothing.
- **Half-way states:** writing cannot be cancelled. If some files were written and others failed, it is a replace that changed
  something, and undo restores the files it wrote. A window closed during the write keeps no copies.
- **Restart:** unchanged. The copies are deleted when Folio closes, so nothing is offered after a restart.

Considered and not chosen: hiding the button after a replace that changed nothing. The summary is the only place that offers the
undo, so a refused replace would then have taken away the way back from the one before it.

Platforms: view model logic only; the same on every platform.
