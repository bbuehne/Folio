# 0833. Local history: a version of a document each time it changes, kept in Folio's data folder

- **Status:** Proposed (owner decisions q38 to q41 pending; the parts marked *Decided* are the orchestrator's)
- **Date:** 2026-12-16
- **Tasks:** folio-d64.1 (epic folio-d64)
- **Builds on:** [ADR 0026](0026-persistence-locations.md) (data locations), [ADR 0351](0351-diff-view-in-the-page.md) (diff view),
  [ADR 0375](0375-reads-and-other-programs-replace-renames.md) and [ADR 0832](0832-shared-reads-open-read-close-on-one-thread.md)
  (reads never block an agent's write), SPEC 5.3 (a user file is changed only by an explicit save)

## Context

Folio's job is to be a live, safe window onto files that AI agents rewrite. Today it shows the newest version and, for an
external change to a tab with unsaved edits, a diff against the buffer (ADR 0351). Once an agent has rewritten a file twice,
the earlier text is gone unless the folder is in git and the agent committed. "What did the agent change in the last hour?"
and "put back the version from before it started" have no answer in Folio.

What already exists and shapes the design:

- `FileChangeMonitor` reports every external change to a watched file with the new content's SHA-256 and, up to
  `MaxContentBytes`, its bytes (`FileContentSnapshot.Bytes`). A snapshot of an external write therefore needs **no extra read of
  the user's file**: nothing new can hold a handle an agent's rename-over would trip on (ADR 0375, 0832).
- Folio's own saves go through `DocumentFile`/`AtomicWriter`, which have the exact bytes written.
- The page already hosts Monaco's diff editor (ADR 0351) with next/previous-change keys.
- `%LocalAppData%\FolioApp` survives updates and uninstall; only `Cache` is removed by uninstall and treated as regenerable
  (ADR 0026). History is not regenerable, so it is not in `Cache`.

## Decision

### Decided (orchestrator)

- **Storage.** `<LocalRoot>\History\`:
  - `blobs\<sha256>`: each distinct content once (content-addressed, exact bytes, written with `AtomicFile`). Identical
    versions of one file, or the same text in two files, are stored once.
  - `files\<sha256 of the normalized full path>.jsonl`: one line per version of that file: time (UTC), kind (`opened`,
    `external`, `saved`, `restored`, `deleted`, `renamed`), content hash, length, the path as written, and for `external` the
    previous hash. Appended under a per-file lock (`CacheFileLock` pattern) with Folio's shared-read rules; a torn last line is
    ignored on read.
  - Garbage collection removes blobs no index line refers to, after retention trims the indexes (startup, idle, off the UI
    thread, never while a write is in flight; same safety rules as ADR 0829).
- **Exact bytes.** A version is the file's bytes, not the decoded text: encoding, BOM, line endings and the final newline are
  part of the version. Diffs decode both sides with the document's detection rules (SPEC 5.3) and say so when two versions
  differ only in encoding or line endings.
- **Capture points.** From the monitor's event (external), from the save path after a successful write (saved), and once
  when a file is opened and its bytes were read anyway (opened) — never by an extra read of the user's file. Files above
  `MaxContentBytes` (no bytes in the event) are not kept; the history panel says so.
- **Viewing.** A History panel per tab: versions newest first (time, kind, size change, "agent" vs "you" where Folio
  knows: `external` vs `saved`), select one to see it rendered read-only, select two to diff them in a read-only diff mode of
  the existing diff view (two version models, no accept buttons). Keyboard and screen reader rules as ADR 0351.
- **Privacy.** History stays on this machine in Folio's data folder; nothing is sent anywhere. Settings get "Clear history"
  (all) and the panel "Clear this file's history". The indexes hold file paths; the README and Settings state where history
  lives and that uninstalling keeps it (like settings), with the folder to delete.
- **Failure behaviour.** A history write that fails (disk full, permission) is logged and the document keeps working; history
  is never a reason a save or a reload fails.

### For the owner (queued as q38 to q41, one group)

1. **Which files** (q38): open tabs only (cheap, no new reads) or also every file that changes in the open workspace folder
   (covers files an agent touches that you never opened, but means reading them, so new handles on agents' files).
2. **Which versions** (q39): every external change and every Folio save plus the version at open, or external changes only.
3. **Retention and default** (q40): on by default, keeping each file's versions for 30 days, at most 200 versions per file and
   1 GiB in all (oldest go first); or off by default.
4. **Restore** (q41): put the old version into the tab as an unsaved change (one undo step; Save writes it; matches SPEC 5.3's
   explicit-save rule) or write the file at once after a confirmation.

## Consequences

- Disk use grows with agent activity; the caps and dedupe bound it, and the panel and Settings show the space used.
- The capture path adds one blob write per change. It runs off the UI thread after the event; a burst of agent writes is
  coalesced only by the monitor's existing debounce, so every distinct version the monitor reports is kept.
- Versions the monitor never saw (written and overwritten inside its quiet period, or while Folio was closed) are not in
  history. The panel says history covers what Folio saw while running.
- A new read-only mode of the diff view and a new panel: accessibility and Snap screenshots in the build tasks.

## Alternatives considered

- **Git (a hidden repository).** Gives deltas and tooling, but adds a dependency or a git requirement, stores paths of every
  file in one repository, and makes exact-bytes guarantees depend on git settings (autocrlf). Rejected.
- **Deltas between versions.** Smaller on disk for large files with small edits, but restore then depends on every earlier
  delta; full blobs with dedupe are simpler and each version stands alone. Revisit if disk use is a problem in practice.
- **Snapshots next to the user's file** (`.folio-history\`). Visible to agents and version control, and changes the user's
  folder. Rejected (Folio never changes a user's folder except on explicit save).
