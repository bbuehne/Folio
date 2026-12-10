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
