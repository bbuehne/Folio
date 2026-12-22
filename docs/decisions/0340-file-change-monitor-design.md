# 0340. File change monitor: watcher, coalescer, probe, events

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.1

## Context

SPEC 5.4 makes external change detection the highest-priority feature and says `FileSystemWatcher` alone is not
enough: debounce, content-hash comparison, atomic save patterns, overflow recovery and a polling fallback are required.
ARCHITECTURE 4.4 sketches the pipeline; section 7 says watcher callbacks only enqueue and a dedicated consumer does the
rest. The agent simulator (`tools/agent-sim`) lists the save patterns agents use: in place, truncate + write, temp +
rename, temp + delete + rename, delete + create, rename away, append, VS Code (truncate), git checkout (unlink +
recreate), vim (rename to `name~`, write fresh, delete backup). The per-document state machine (reload, banners,
grace window) is folio-e33.3 and consumes this monitor's events.

## Decision

`Folio.Core.Watching.FileChangeMonitor` (public host) around `ChangeMonitorEngine` (internal, synchronous logic).

- **Watchers.** One `FileSystemWatcher` per watched directory (non-recursive for files, reference-counted per folder;
  recursive for a watched folder root), 64 KB buffer, filters FileName, DirectoryName, LastWrite, Size, CreationTime.
  Callbacks only write to an unbounded `Channel`. Each watcher has an id; notifications from a released or replaced
  watcher are ignored by id.
- **One processing loop** (thread pool) owns all state: it reads commands, notifications and timer ticks from the channel,
  runs the engine, and re-arms one `ITimer` from the injected `TimeProvider` for the engine's next due time.
- **Coalescing.** Per path: trailing debounce of 75 ms (`QuietPeriod`) capped at 400 ms after the first event (`MaxDelay`),
  so a stream of writes is still probed at least every 400 ms. Rename notifications touch both names; a rename of a watched
  file away records the new name as a hint.
- **Probe.** Stat, then read the whole file with `FileShare.ReadWrite | FileShare.Delete` and close it, hash with SHA-256,
  stat again. If size or time moved during the read, the read is discarded and retried after the quiet period (at most 5
  times), so a half-written state is not reported when it can be avoided. Sharing violations and other read errors retry
  with backoff (25 ms doubling to 1 s, 10 attempts, about 4 s), then one `Unreadable` event, then retries at the poll interval.
  Files above `MaxContentBytes` (512 MB, the document load limit) are hashed while streaming and reported without bytes.
- **Hash decides.** An event is raised only when the hash differs from the last known hash. Same content: only the known
  size and time move. Events carry the bytes that were hashed, so a reload decodes exactly that content.
- **Delete pairing.** A watched file that is missing is re-checked after `DeleteConfirmDelay` (300 ms) before `Deleted`
  is reported. Delete + create, temp + delete + rename, git checkout and vim's backup rename therefore arrive as one
  `Changed` (or nothing if the content is the same). A deletion that lasts longer is `Deleted` (with `RenamedTo` when a
  rename away was seen and the new name exists); if the file comes back the monitor reports `Reappeared` with its content
  and whether it differs. The "treat as a modification within a few seconds" window is the state machine's.
- **Errors.** `InternalBufferOverflowException` keeps the watcher and re-probes every file of that directory (or rescans the
  folder tree). Any other watcher error replaces the watcher; if a watcher cannot be started (folder missing, share
  without notifications) the paths are polled at the poll-only rate and a new watcher is tried every 5 s.
- **Ignored names.** Folio's own save scratch files, `.~<name>.<12 hex>.folio-tmp` and `.folio-bak` (`AtomicWriter`), are
  never probed or reported (`PathPolicy.IsFolioScratchFile`).
- **Events** (`Events`, a `ChannelReader<ChangeEvent>`, single reader, in order): `FileChange` with kind `Changed`,
  `Deleted`, `Reappeared` or `Unreadable`, the previous hash and a `FileContentSnapshot`; `FolderEntryChange` for watched
  folders. Events are written by the processing loop; consumers read on any thread and marshal to the UI themselves.
- **Starting.** `WatchFile(path, knownSha256)` takes the hash the caller loaded, so a change between load and watch is
  reported at once; without it the first probe takes the current content silently.
- **Folders** (for M5): snapshot of size and time per entry under the root (excluded folders not descended into, directory
  links not followed); notifications are coalesced per folder and diffed against the snapshot; a clean rename is one
  `Renamed`; a created, deleted or renamed folder is one event for the folder, not one per child; overflow, watcher errors
  and the periodic rescan diff the whole tree. Folder content is not hashed: documents in a folder are watched with
  `WatchFile` too.
- **Disposal** stops the loop, disposes watchers and the timer, completes `Events` and discards unread events.

## Consequences

- Every timing goes through `TimeProvider`; the engine is tested on `FakeTimeProvider` with a fake file system and fake
  watchers (`ChangeMonitorEngineTests`, `SelfSaveSuppressionTests`, `FolderWatchTests`, `FileChangeMonitorTests`), and a
  smaller set runs against real watchers in a temp folder (`FileChangeMonitorIntegrationTests`).
- The defaults (75 ms, 400 ms, 300 ms, backoff) are judgment calls, not measured against slow disks or antivirus; M8
  should measure them. A delete + create gap longer than 300 ms is reported as `Deleted` then `Reappeared`.
- A probe reads the whole file into memory. Large documents (tens of MB) cost one read per confirmed change.
- Folder snapshots enumerate the whole tree on the processing loop; a very large workspace delays file probes while it is
  scanned. M5 should add its ignore rules through the exclude predicate and measure.
- A file symlink is stat'ed and read through its final target, and the target's folder is watched too. Not covered by a
  test (creating symlinks needs Developer Mode or elevation).

## Amendment 2026-12-10 (folio-53e): a read can make another program's atomic save fail

The probe's "read with `FileShare.ReadWrite | FileShare.Delete`" does not keep out of agents' way: on Windows a rename
*over* a file (temp + `File.Move(overwrite)`, `fs.rename`, `os.replace`) fails with "access denied" while any process has
the file open, whatever its sharing mode. Folio cannot avoid that; it keeps the window short and rare (ADR 0375):

- **Probe:** one open, length and time through the handle, the whole read in one call into a buffer sized (and allocated
  before the open) from the last known length, length and time again, close; hash after the close. No stat by path before
  or after (each was another open). A torn read is detected through the handle (`FileReadResult.Changing`), and retried as
  before. After a failed read, a stat tells a folder or a vanished file (missing) from an unreadable one.
- **Coalescing:** an event on another name in the same folder (an agent's temp file) pushes a pending probe back by the
  quiet period, never past `MaxDelay` after it was first due, so the probe does not land in the save's rename.
- Measured before and after in ADR 0375: a 10 MB file saved at a random pace went from 13% to 23% blocked saves to 0;
  a continuous burst is still probed every 400 ms and can collide (0 to 2.5%).

## Amendment 2026-12-18 (folio-dhs): a failed stat is not a missing file

CI run 50224985713 reported `Deleted` then `Reappeared` during 40 quick rename-overs of a watched file
(`RapidBurst_LandsOnTheFinalContent_WithFewEvents`). The stat used `FileInfo.Exists`, which is false for *any* error, and
its catch block also returned "missing": an access-denied or delete-pending name while another program renames over the
file counted as missing, and two such stats `DeleteConfirmDelay` apart confirmed a deletion.

- `IFileSystemAccess.Stat` returns `FileStat.Missing` only for "not found": the file, a folder on the way to it, or a
  link's final target (`FileNotFoundException`, `DirectoryNotFoundException`, `DriveNotFoundException`, after
  `FileInfo.Exists` says false it asks again with `File.GetAttributes`, which tells the cases apart). Any other failure is
  `FileStat.Unknown` (`Indeterminate`).
- **Probe:** a failed read followed by an indeterminate stat is handled like an unreadable file (the existing read backoff,
  then one `Unreadable`), never as missing. It neither starts nor confirms a deletion: a pending deletion starts over, so
  `Deleted` needs "not found" twice, `DeleteConfirmDelay` apart, with no failed or successful look in between.
- **Poll:** an indeterminate stat schedules a probe (which then applies the rule above).
- **Folders:** an indeterminate stat of an entry emits nothing for it and requests a rescan, which lists the folder without
  opening the entry; a rename whose old name cannot be stat'ed is not taken as a clean rename.
- Consequence: a dropped network share used to become `Deleted` after 300 ms; it is now `Unreadable` after the read backoff
  (about 4 s), which describes it better. A real deletion is reported exactly as before.
- Tests: `ChangeMonitorEngineTests` (transient error during a pending deletion, alone, and a failed read with a real
  not-found), `FolderWatchTests.FailedStat_*`, `PhysicalFileSystemAccessTests.Stat_*`. The integration test is unchanged.

## Amendment 2026-12-18 (folio-pfn): a folder that cannot be listed is unknown, not empty

Same class as folio-dhs, for folder listings. `PhysicalFileSystemAccess.EnumerateTree` skipped a folder it could not list, and
with `EnumerationOptions.IgnoreInaccessible = true` an access-denied folder did not even fail: it listed as empty. A rescan then
diffed against a listing without that folder's contents and reported its whole subtree `Deleted` (and `Created` again once it
could be listed). For the watched root itself the whole tree went.

- `IFileSystemAccess.EnumerateTree` returns a `TreeListing`: the entries plus `Unlisted`, the folders (the root or below) that
  could not be listed. `IgnoreInaccessible` is now false so failures surface. On a listing failure the folder is stat'ed: only
  `FileStat.Missing` (not found) means it is gone (its own entry is dropped; for the root the listing is empty, as before), any
  other result puts it in `Unlisted`.
- **Rescan:** everything known below an unlisted folder is kept as it was, so the diff reports nothing there; folders found
  missing are still reported `Deleted` exactly as before.
- **Re-list:** an unlisted folder schedules a rescan with the read backoff (`InitialReadRetryDelay` doubling to
  `MaxReadRetryDelay`, the same `RetryDelay` as the read retry, not a second mechanism) for `MaxReadAttempts` listings, then only
  at the folder poll interval (30 s local, 5 s poll-only), so a folder that stays unreadable is never listed in a loop. A clean
  listing resets it.
- **Baseline:** a folder that could not be listed in the baseline (or in every rescan since) has no known contents. Its first
  successful listing is a baseline for it: no `Created` events for files that were there all along.
- **Folders added or renamed between rescans:** `AddSubtree` schedules the re-list when part of the new subtree cannot be listed;
  a renamed folder that cannot be listed under its new name keeps its old contents under the new name.
- Not changed: no new event kind; an unreadable folder is silent (the tree and the activity feed simply see no change there
  until it can be listed). The workspace tree's own lister (`WorkspaceTreeLister`, ViewModels `RefreshRootAsync` /
  `RefreshFolderAsync`) is a separate path and still shows an error row or empties the root on a listing failure (folio-fk3).
- Tests: `FolderWatchTests` (subfolder failing once, failing repeatedly with bounded listings then recovering, real deletion,
  root failing, failing at the baseline for root and subfolder, rename whose new name cannot be listed; each fails against the
  engine without the corresponding part of the fix), `PhysicalFileSystemAccessTests.EnumerateTree_*` (a real access-denied
  folder made with a deny ACE for the current user inside the temp folder, and a missing root).

### Platforms

- **Logic:** Core (`ChangeMonitorEngine`, `FileSystemAccess`); no ViewModels or shell change.
- **Platform services:** file watching / listing behind `IFileSystemAccess`; the Windows implementation is the one above.
- **macOS:** same rule. `EACCES`/`EPERM`/`EIO`/`EBUSY` on `opendir` map to `Unlisted` (.NET surfaces them as
  `UnauthorizedAccessException`/`IOException`), `ENOENT`/`ENOTDIR` on the re-stat to gone. FSEvents does not change the rescan diff.
- **iOS companion:** not applicable (no folder watching; it shows what the desktop reports).
- **Data and protocol:** none stored or sent; event types unchanged.
- **Web layer:** not affected.
- **Linux (later):** same mapping as macOS; a folder whose permissions drop under inotify is handled the same way.

## Amendment 2026-12-18 (folio-fk3): the workspace tree's lister follows the same rule

The workspace tree has its own lister (`WorkspaceTreeLister`, used by `WorkspaceViewModel`). A failed listing of an already
loaded folder (IOException, UnauthorizedAccessException) no longer empties the root or replaces a folder's rows with an error row:
the rows, expansion and selection stay, the root's `Error` or the folder row's `Warning` says why (non-destructively, with an
accessible name), and the folder is re-listed with a bounded backoff (4 retries, doubling from 2 s to at most 30 s; then only on
the next change or explicit refresh, so never a tight loop). A success clears the state. Rows go only when the folder is
confirmed gone: `DirectoryNotFoundException` and `FolderExists` false. A folder that fails on its first expansion shows the
error row (nothing to keep) and is retried by expanding again, by Refresh, and by the same backoff. This supersedes the "not
changed" note above.

### Platforms

- **Logic:** ViewModels (`WorkspaceViewModel`, `WorkspaceItemViewModel`) and one Core method (`WorkspaceTreeLister.FolderExists`).
- **Platform services:** none new; listing stays behind `IWorkspaceFileSystem`.
- **macOS:** same rule (the exception mapping is the file system's). The XAML warning glyph is the only shell part; a macOS tree
  binds `Warning`/`AccessibleName` the same way.
- **iOS companion:** not applicable.
- **Data and protocol:** none.
- **Web layer:** not affected.
- **Linux (later):** same as macOS.

## Amendment 2026-12-19 (folio-a0n.5): the engine hashes what the probe read

`IFileSystemAccess.Read` returns the bytes of files up to `MaxContentBytes` unhashed; the engine hashes them (`ProbeHasher`), and
while a file grows it hashes only the bytes after the part it verified byte for byte against the bytes it hashed last. One read per
probe as before; every hash is still of exactly the bytes read. Details and the correctness argument: ADR 0846, addendum folio-a0n.5.

## Amendment 2026-12-21 (folio-yzu.4): one failure does not end live updates

Any unexpected exception (an exclude callback that threw, out of memory while reading a very large file) used to end the one
processing loop and complete `Events` with it. Nobody observed that: live updates stopped for the whole app and tabs still said Live.

- **Per path:** what the file system calls throw beyond the failures they report stays with the path: a read that throws is a failed read
  (backoff, then one `Unreadable`), a stat that throws is unknown, a listing that throws leaves the folder unlisted (backoff), an exclude
  callback that throws skips the folder it was asked about, a watcher that cannot start for any reason is polled. Each is logged, once per
  episode where it repeats.
- **The loop:** what still escapes a pass is logged as an error and the engine is rebuilt: a fresh engine takes over every watch (user
  counts, known hashes, last folder listings) and looks at everything again, so a change made meanwhile is reported. The pause is 1 s,
  doubling to 60 s per failure in a row, so a fault that stays cannot spin. 10 s without a failure ends the episode.
- **Saying so:** after 3 failures in a row a `WatchingStateChanged(false)` goes out on `Events`, and `WatchingStateChanged(true)` once it works again.
  The monitor never gives up by itself; only a failure of the recovery completes `Events` with an exception.
  `ExternalChangeService` marks every tab as not watching (ADR 0838 addendum) and the app shows the existing notice bar under the menu
  (`RecoveryNoticeKind.WatchingStopped`: polite live region, no focus, ADR 0114), behind a crash notice that is still showing.
- **Other owners:** the LaTeX dependency watcher and the served-files watcher have monitors of their own, so they restart the same way and
  log. They show no notice: the document's own monitor is the one that matters to what the user may lose, and a rendered view can be
  refreshed by hand. The folder tree uses the documents' monitor.
- **A watcher that fails right after every start** used to be stopped, started and its folder rescanned with no pause. The first error still
  replaces it at once; another within 5 s of a start waits 5 s, doubling to 60 s, while its files are polled every second and its folders every
  5 s (the poll-only rates). A watcher that ran 5 s or longer starts over.
- Tests: `ChangeMonitorFailureTests` (Core), `WatchingFailureTests` (ViewModels).

### Platforms

- **Logic:** Core (`ChangeMonitorEngine`, `FileChangeMonitor`) and ViewModels (`ExternalChangeService`, the notice). Nothing is Windows-only.
- **Platform services:** unchanged (`IFileSystemAccess`, `IDirectoryWatcherFactory`); a port's watcher may throw anything.
- **Shell:** binds the existing notice bar and status text; a macOS shell does the same.
- **iOS companion:** not applicable. **Data and protocol:** none.

## Amendment 2026-12-21 (folio-5xd.3): one loop per drive or share

The single processing loop described above is now one per place, each on its own thread, so a share that does not answer holds up only its
own files (ADR 0858, with its Platforms section). The engine and its rules are unchanged.
