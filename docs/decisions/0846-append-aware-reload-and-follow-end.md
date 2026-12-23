# 0846. Append-aware reload of a growing file, and Follow end

- **Status:** Accepted (revisit)
- **Date:** 2026-12-19
- **Tasks:** folio-a0n.3 (follow-up folio-a0n.5)
- **Builds on:** [ADR 0839](0839-text-and-config-file-associations.md) decision 5, [ADR 0838](0838-per-tab-watch-mode.md) (per-tab
  watch mode), [ADR 0340](0340-file-change-monitor-design.md), [ADR 0343](0343-per-document-change-state-machine.md),
  [ADR 0347](0347-reload-never-discards-input.md), [ADR 0833](0833-local-history.md), [ADR 0834](0834-change-highlights.md)

## Context

A Live tab on a log that grows all the time went through the full reload path on every write (at most four per second,
`MinReloadInterval`): the monitor reads and hashes the whole file (ADR 0340), the whole file is decoded with the round-trip
check, the state machine compares the whole text, the host computes a line diff of the whole text for `doc.applyEdits`, and local
history stores every version. Measured facts from the code: the page was already sent only the line diff, not the whole text;
reloads above 1 000 000 characters were already sent without change marks (`MaxHighlightedReloadChars`).

## Decision

1. **Append detection (Core, `DocumentAppend.TryDecode`).** A change is an append when the file is longer than the bytes the
   unedited buffer was read from and the SHA-256 of its first `Disk.Length` bytes equals that buffer's `Disk.Sha256` (an exact
   check over the bytes the monitor already holds; the length alone, or a window at the end, is never trusted: a same-length
   rewrite, a truncation, a rotated file and an edit in the old part plus growth all fail it). Only the added bytes are decoded,
   strictly, in the buffer's encoding, and the result is built by concatenation, re-parsing only the buffer's last line (two
   when it ends with a CR, so a CRLF split across the boundary becomes one terminator). The result is required to be exactly what
   `DocumentCodec.Decode` gives for the whole file; whatever cannot be proved falls back to the whole-file decode as before:
   encodings whose detection depends on the whole content (Windows-1252, UTF-16 without a BOM), a BOM that detection would now
   read differently, a NUL or binary-looking text in the sample, a character or surrogate pair split at the end (the writer is
   mid-way; the next write completes it), a partial code unit, a read-only buffer, a buffer whose in-memory line structure is not
   the parsed one, forced encodings, and anything past the size limit. A randomized test checks the equality over 3000 growths in
   five encodings with cuts at every byte position.
2. **Where it is used (ViewModels).** `ExternalChangeService` asks the tab, on the UI thread, for its append base (the text of a
   tab that is Live, unedited, not diverged or detached, editable and from a file) and decodes off the UI thread with it.
   `DiskContent.Append` then carries the base and the page edits. The state machine's rules do not change: a dirty buffer still
   gets Diverged, Monitored still gets its notice (and Monitored tabs get no base), Static reads nothing. The append only lets
   the comparison answer without comparing the text (`DiskComparison.Compare(buffer, content)`), and lets the reload send its
   one insertion at the end instead of the line diff (`IEditorPageLink.ApplyAppendAsync`, `PageReplacement.Edits`), page first as
   every reload (ADR 0347): a keystroke that races it wins and the append is abandoned. If the tab's text is no longer the base
   when the reload runs, the line diff is used as before.
3. **Follow end.** A per-tab toggle (`DocumentTabViewModel.FollowEnd`, View > Follow End, command `view.followEnd`, palette). Default
   **on for `.log` files, off for every other type**; the default follows the path (Save As), a user choice stays for the tab's
   life. Not saved with the session (revisit if the owner wants it remembered like the watch mode, q50). The host sends
   `followEnd: true` with reload `doc.applyEdits` and with `doc.open`; the page scrolls to the new end only when the last line was in
   view before the edit, so a reader who scrolled up keeps their place and following resumes once they are back at the end. A
   `doc.open` with Follow end and no restored view state opens at the end. Raw editor only (logs have no rendered view;
   since [ADR 0874](0874-live-log-view.md) they have one, which follows by the same rule, and `.jsonl` and `.ndjson` count as logs).
   Turning the toggle on does not scroll at once; the next write does, if the end is in view.
4. **Change marks.** Appends keep the existing rule: the appended lines are marked (with the default `untilNextWrite`, the
   newest append replaces the previous marks), and above 1 000 000 characters no marks, as for every reload. Not skipped for
   Follow end: the marks show what just arrived.
5. **Local history.** A version proved to be an append is recorded at most once per 5 minutes
   (`HistoryCapture.AppendRecordInterval`, measured on the changes' own times): each skipped version is a prefix of the next, so
   no text is lost while the file only grows. The newest held-back version (its bytes, in memory, one per file) is recorded
   before any other version of that file (a rewrite, truncation, rotation, deletion or Folio save), when the tab stops watching
   the file, and when the capture is disposed. Monitored tabs (no append base) record every version as before. Known gap: if
   Folio is killed, the held-back version (at most 5 minutes of growth) is not recorded; while the file still holds it, nothing
   is lost.

## Consequences

- A growing log no longer costs a whole decode, a whole-text compare and a whole-text line diff per write; the bridge sends only
  the added lines; history grows by at most one version per 5 minutes.
- Still whole-file per write: the monitor's read and SHA-256 (ADR 0340, unchanged, data-safety contract) and the prefix hash of
  the append check, so two hashing passes per write. folio-a0n.5 designs a monitor-level tail read. The 512 MiB document limit
  is unchanged: past it the existing "too large" notice appears.
- Bridge: optional `followEnd` on `DocOpenPayload` and `DocApplyEditsPayload` (generated C#, schema, golden
  `doc.applyEdits.request.follow-end.json`); old pages ignore it.

## Platforms

- **Logic:** Core (`DocumentAppend`, `DiskContent.Append`, `DiskComparison`), ViewModels (base selection, apply path, Follow end,
  history policy), web layer (scroll decision in `EditorSession`). The shell only has a menu item.
- **Platform services:** file watching only, through the existing `IFileChangeSource`; nothing new.
- **macOS:** same (the decode and policy are OS-neutral; FSEvents feeds the same monitor events).
- **iOS companion (iPhone, iPad):** desktop only; a companion showing a live log would use the same Core decode.
- **Data and protocol:** nothing stored (Follow end is not persisted); the bridge field is an optional boolean, versioned with
  the protocol.
- **Web layer:** Monaco API only (`getVisibleRanges`, `revealLine`), works in WKWebView.
- **Linux (later):** `.log` matching is case-insensitive on every platform; nothing else.

## Alternatives considered

- **Trust growth plus a hash of a window before the old end:** cheaper, but an edit in the old part outside the window plus
  growth would silently show wrong text. Rejected.
- **A tail view separate from the editor:** a second model and view to keep in step; the insert-at-end reload gives the same
  result in the existing editor.
- **Record every append in history but deduplicate blobs:** each version is a different blob; the store would still grow by the
  whole file per write.

## References

- SPEC 5.3, 5.4; ARCHITECTURE 4.2 to 4.4; folio-a0n.3, folio-a0n.5.
- Monaco `ICodeEditor.getVisibleRanges`, `revealLine(lineNumber, ScrollType)`: `monaco-editor` 0.58 `editor.api.d.ts` in the pinned
  package (`src/Folio.Web/node_modules/monaco-editor/esm/vs/editor/editor.api.d.ts`).

## Addendum 2026-12-19 (folio-a0n.5): a growing file is hashed once, in its added bytes

The Consequences above left two whole-file SHA-256 passes per write: the monitor's (ADR 0340) and the append check's prefix hash.
Options weighed:

- **(a) Resume a SHA-256 state of the known prefix and hash only the tail.** On its own this trusts that the old bytes did not
  change, which a hash state cannot show: it is the length-growth trust this ADR rejects. Exact only if the old bytes are
  verified, and verifying them by hashing is the pass we want to remove.
- **(b) Full verification every N writes or seconds, length plus a window of the last K old bytes in between.** An edit in the
  old part outside the window would be shown as wrong text until the next full check. Rejected, as above.
- **(c) One streamed hash shared by the monitor and the append check.** Exact, removes one pass for sure.

**Chosen: (c), plus (a) made exact by comparing instead of hashing.** The monitor already reads the whole file on every probe
(one read, ADR 0375; the read is not optional: it is what sees an edit anywhere). It now hashes what it read itself
(`ProbeHasher`; `IFileSystemAccess.Read` returns the bytes unhashed, except above `MaxContentBytes` where it still hashes while
streaming):

1. **While a file grows**, the engine keeps for it the bytes the last probe hashed and the SHA-256 state that consumed exactly
   those bytes (`HashCursor`; the bytes are the same memory the last event carried, not a copy). A new read whose first bytes are
   **byte for byte** those bytes (`SequenceEqual` over the whole old part, not a window, not the length) is hashed by continuing
   that state over the added bytes only. SHA-256 is a function of the byte sequence, so the result is the SHA-256 of exactly the
   bytes read: the "hash is always of exactly these bytes" contract (`FileContentSnapshot`, `LastSeenSha256`, self-save
   classification, local history) is unchanged. A read that differs anywhere in the old part, is shorter, or has no kept state is
   hashed whole, as before.
2. **The append check's prefix hash comes from the same pass.** The snapshot carries `Prefix`: the SHA-256 of exactly its first
   N bytes, N being the length the monitor knew before the read (in case 1 that is the kept state's hash; in a whole pass it is
   read from the state midway with `IncrementalHash.GetCurrentHash`, .NET 10 `System.Security.Cryptography` reference docs).
   `DocumentAppend.TryDecode` uses it only when N is the base buffer's length, and still compares it with the base's
   `Disk.Sha256`; otherwise it hashes the old part itself as before.
3. **What is kept, and for how long.** The state is kept only after a read that was a growth (longer than the length known
   before); it is dropped on a rewrite, a truncation, a confirmed deletion, when the file is unwatched, when the monitor is
   disposed, and `GrowthHashRetention` (30 s) after the last growth (checked on the stat poll). So a file that is not growing holds
   nothing, and a growing one holds at most one copy of its last content in the monitor for 30 s after it stops. Torn reads
   (`Changing`) are not hashed at all now (they were hashed and discarded before).

**Cost** for a file growing by small writes: before, every write hashed the whole file twice; now the read and a memory
comparison stay whole-file, but SHA-256 runs over each byte at most twice in the file's growth episode (once in the first read,
once in the whole pass of the first growth that starts the kept state; then only added bytes). `GrowthHashingTests` counts it:
96 000 bytes grown by 50 writes to 144 000 hash 240 000 bytes in all; before, about 12.1 MB.

**Not changed:** the debounce, delete grace, unreadable backoff, self-save suppression and the event contract; one read per probe;
files above `MaxContentBytes` (512 MiB) are still hashed whole while streaming and reported "too large" (they cannot be shown, so
an append path for them would only save CPU on a file the user cannot view; keeping their bytes for comparison is not an option at
that size). The memory comparison is still linear in the file size; it is not a hash, and it is what makes the result exact.

### Platforms

- **Logic:** Core only (`ProbeHasher`, `ChangeMonitorEngine`, `FileSystemAccess`, `FileContentSnapshot.Prefix`,
  `DocumentAppend`). ViewModels unchanged: they pass the snapshot to `DiskContent.Decode` as before.
- **Platform services:** none new; the read stays behind `IFileSystemAccess`.
- **macOS:** same (OS-neutral .NET code; `IncrementalHash` SHA-256 is available on every platform .NET supports).
- **iOS companion (iPhone, iPad):** not applicable (no file watching).
- **Data and protocol:** nothing stored or sent; `FileContentSnapshot.Prefix` is an in-process optional property.
- **Web layer:** not affected.
- **Linux (later):** same as macOS.
