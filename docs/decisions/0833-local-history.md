# 0833. Local history: a version of a document each time it changes, kept in Folio's data folder

- **Status:** Accepted (2026-12-16; owner decisions q38 to q41, the rest the orchestrator's, revisit)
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

### Owner decisions (2026-12-16, q38 to q41)

1. **Which files:** open tabs only. No new reads of files Folio does not already watch; the workspace folder may follow later.
2. **Which versions:** the version at open, every external (agent) write, and every Folio save.
3. **Retention and default:** on by default; each file's versions are kept 30 days, at most 200 per file, at most 1 GiB in all;
   the oldest go first. Settings can turn it off and change the caps.
4. **Restore:** puts the chosen version into the tab as an unsaved change (one undo step); the file changes only when the
   user saves (SPEC 5.3). A version whose bytes do not decode with the tab's encoding is offered as text with a note, never
   written silently.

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

## Addendum (2026-12-16, folio-d64.1.1): store locking, record/collect ordering, and details of the store

Status of this addendum: **Accepted (revisit)**, decided while building `Folio.Core.History.HistoryStore`.

**The problem.** A record is two steps: write the blob (when the content is new), then append the index line. Garbage
collection deletes blobs that no index line refers to. If a collection ran between the two steps it would delete the blob the
line is about to name. The same happens with dedupe: a record that finds the blob already there (so writes nothing) can race a
collection that has just found that blob unreferenced (its last line was trimmed). A grace period on the blob's age does not
cover the dedupe case (the blob is old), and touching the blob's time to refresh it is itself racy.

**Decision: a cross-process reader-writer lock, `History\store.lock`.** A file held by an open handle, so the OS releases it
when a holder exits or crashes (as `CacheFileLock`, ADR 0202), and it works between Folio processes:

- *Shared* (read access, sharing read): a record holds it from before the blob check until after the line is appended. Records
  never exclude each other.
- *Exclusive* (read-write access, no sharing): trim + collection (`MaintainAsync`), Clear this file's history, Clear all.
  Under it no record is in flight, so the set of referenced hashes read from the indexes is exact, and any `*.tmp` left by
  `AtomicFile` is a crash leftover and is removed.
- Lock order is store lock, then the per-file `files\<key>.lock`; every per-file lock holder holds the store lock, so an
  exclusive holder may delete lock files whose index is gone.
- Waits poll (25 ms store, 10 ms file) on real time, up to `HistoryOptions.LockTimeout` (30 s); a record that times out returns
  `Busy` (logged), a maintenance pass that times out returns `Busy` and is retried later. Collection runs off the UI thread
  and is short (directory listings plus small index files), so records seldom wait.

**Crash consistency.** The line is appended only after its blob exists (written with `AtomicFile`: temp, flush, rename). A
crash can leave an unreferenced blob (collected later), an `AtomicFile` temp (removed under the exclusive lock), or a torn last
index line: reads skip a line without its newline and the next append under the file's lock cuts it off first. A failing
append cuts its partial line back, best effort.

**Other choices made while building (revisit with the capture and panel tasks):**

- *File key:* SHA-256 of `RecentPath.Normalize(path).ToUpperInvariant()` (the identity of recent files and tab colours,
  ADR 0059, compared without case as Windows does). Two spellings of one path share one history.
- *Opened* versions equal to the file's newest version are not added again (`AlreadyCurrent`): reopening an unchanged file
  adds nothing. Saves, external changes and restores are always added, even with equal bytes.
- *Deleted* may be recorded without content (hash null, length 0); every other kind needs bytes or a hash already stored.
- *Existing blob:* not written again when its length matches (content addressed); a blob of the wrong length is rewritten.
  Reads always verify the SHA-256 and report `Corrupt`/`Missing`, never throw.
- *Total cap* counts distinct blob bytes on disk, each once; index files are not counted (a few hundred bytes a version).
  Retention order: age, then versions per file, then the total, oldest first across all files (equal times by line order).
- *Disabled* stops recording only; existing history stays readable and is still trimmed by maintenance.
- *Rewrite drops unknown lines:* an index is rewritten only when retention removes lines; torn or unknown lines (for example a
  kind a later Folio adds) are dropped by that rewrite. A later version of the format should keep unknown lines verbatim.
- *Deletion safety (ADR 0829):* only plain files directly in `blobs` (`<64 hex>`, `<64 hex>.<32 hex>.tmp`) and `files`
  (`<64 hex>.jsonl`, `.lock`, `.jsonl.<32 hex>.tmp`); links and other names are counted as ignored and never followed or
  deleted; a `History`, `blobs` or `files` that is a link (or a file) makes every operation refuse, and nothing is created
  through it.

## Addendum (2026-12-16, folio-d64.1.2): capture points, the queue and its backpressure, maintenance cadence

Status of this addendum: **Accepted (revisit)**, decided while wiring capture.

**Capture points (no extra read of a user file).** `DocumentLoadResult.Bytes` and `SaveResult.Bytes` now carry the bytes a load
read and a save wrote. `opened`: a file opened from disk, a session-restore load, Revert and Reopen with Encoding (each read
the file anyway; an unchanged file adds nothing, `AlreadyCurrent`). `external`: `ExternalChangeService.DeliverAsync`, only for
a path an open tab watches, with the monitor's bytes, hash and previous hash; the event as the monitor sent it, so bytes that
do not decode are still kept. `deleted`: without content, naming the previous hash. A rename away seen by the monitor is
recorded as `deleted` at the tab's path: the index line has no "renamed from" field and the new path is not an open tab.
`renamed`: Folio's own move of an open file (the tree's Rename), naming the stored hash. A change above the monitor's
`MaxContentBytes` arrives without bytes and is not kept (logged and counted). `saved`: Save, Save As and autosave (same path).
Replace in Files changes open tabs as unsaved edits, so their version is the next save.

**One queue, one worker (`HistoryRecorder`).** Captures are queued in the order the UI thread saw them and written by one
worker on the thread pool. One queue for all files keeps each file's versions in order (as required) and also keeps
cross-file order, keeps disk work single-file at a time (records are short: a blob write and a line), and lets maintenance run
on the same worker between records, so a pass never waits on Folio's own records and vice versa. A per-file queue would let a
slow file not hold up others, but the store's per-file lock already serialises each file and the cost is not worth the extra
moving parts now; revisit if one huge file's record measurably delays others.

**Backpressure: bounded, drop the oldest pending.** At most 256 captures and 64 MiB of pending content; a new capture that
would pass either drops the oldest pending captures (never the one in the store, never the new one; a single capture larger
than 64 MiB is kept when it is alone). Each drop is counted and logged with the hashed path. Rejected alternatives: blocking
the caller (the UI thread or the monitor's reader must never wait on disk), dropping the newest (the newest version is the one
a user most likely wants back), unbounded (an agent rewriting a large file in a loop on a slow disk would grow memory without
limit). The monitor's debounce already coalesces most bursts, so in practice the bound is reached only when the history disk is
much slower than the agent.

**Live switch.** `history.enabled`, `history.maxAgeDays`, `history.maxVersionsPerFile` and `history.maxTotalBytes` (additive
keys) map to `HistoryOptions` through `HistoryOptions.FromSettings` and are applied on every settings change. Off refuses new
captures, discards pending ones and the store refuses any record already started; existing history stays (and is trimmed).

**Maintenance cadence.** A pass is requested at startup idle (with the LaTeX build-folder pruner and the recent-list pruner),
after every 100 stored versions, and one hour after the previous timed request while Folio runs. Requests run on the
recorder's worker after the queued records, never on the UI thread. At exit the recorder stops accepting captures, cancels a
running pass at once, gives queued captures up to 3 s, then cancels and waits at most 2 s more; anything left is logged as
abandoned (it was not seen by the store, so nothing is half-written).
