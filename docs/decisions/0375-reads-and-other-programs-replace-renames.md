# 0375. Folio's reads can make another program's atomic save fail; keep them short and rare

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-53e

## Context

On Windows 11 (build 26200, NTFS), while any process has a file open, renaming another file over it fails, whatever
sharing mode the open used, `FileShare.ReadWrite | FileShare.Delete` (`SharedFile.Sharing`) included: .NET
`File.Move(overwrite: true)` throws `UnauthorizedAccessException`, Node `fs.renameSync` gives `EPERM`, Python `os.replace`
gives WinError 5 (checked by the orchestrator for folio-53e). Only a renamer that asks for POSIX rename semantics is not
blocked, and those tools do not. Write a temp file, then rename it over the target, is how most agents and editors save.
So every Folio read of a watched file opens a window in which an agent's save fails; an agent that does not retry reports
an error. ADR 0031, 0340, ARCHITECTURE 4.4, the `SharedFile` summary and PROGRESS said these saves were never blocked.
That was false. It cannot be made true by Folio alone: a read needs an open handle.

Measured for this ADR (scratch programs, same machine):

- A stat by path (`FileInfo`, `GetFileAttributesEx`) opens the file too and blocks renames for about 4 to 8 microseconds.
- A directory query (`FindFirstFileExW` with the file's name) does not open the file and blocked 0 of 2,082 renames. But on
  NTFS the size and time it returns are the directory entry's copy, which is updated when a writer closes the file: while
  a process holds the file open and writes, it shows the old size and time. `FileSystemWatcher` was also silent for such
  writes (6 appends with `Flush` over 1 s, no event until close). A stat by path sees them at once.

## Decision

The monitor and the other readers keep the time a file is open as short as possible and open it as rarely as possible:

- **One open per probe, for the read only.** The probe no longer stats the path before and after the read (each stat was
  another open). It opens the file once, takes length and time through that handle, reads into a buffer sized from the
  length plus one byte (one read call for the content and one that confirms the end on a local file), takes length and time
  again, and closes. A torn read is detected through the same handle (`FileReadResult.Changing`). Hashing and any copy
  happen after the close. The buffer is allocated and its pages touched before the open, sized from the last known length
  (`sizeHint`), so allocation and page faults are not spent with the file open. A failed read is followed by a stat only
  then, to tell a folder or a vanished file from an unreadable one. Files above `MaxContentBytes` (512 MB) are still hashed
  while streaming, with the file open for the whole hash.
- **Wait out a save next to the file.** An event on another name in a watched file's folder (an agent writing the temp file
  it will rename over the watched file) pushes that file's pending probe back by the quiet period (75 ms), never past
  `MaxDelay` (400 ms) after it was first due. The rename's own event then schedules the probe after the save. A rename that
  failed produces no event for the watched file, so it does not cause re-reads.
- **Stat polling stays a stat by path** (every 2 s, 1 s for poll-only paths), not a directory query: the directory entry
  would hide the live state of a file a process keeps open, and the stat's few microseconds every 2 s give about 3 in a
  million renames. A read follows only when size or time differ from what is known.
- **The hash sweep is rare and skips recently read files** (ADR 0342 amendment): 10 minutes instead of 30 s, restarted by
  every probe.
- **Reload needs no second read.** It already uses the bytes the probe read (`DiskContent.Decode` of the event's
  snapshot, `ExternalChangeService.DeliverAsync`); explicit Reload and Show changes use the notice's content. Verified,
  not changed.
- **Other readers** read whole and close before hashing or decoding: `SharedFile.ReadAllBytes` / `ReadUpTo` /
  `ReadUpToAsync` (settings, recent files, session file and hot-exit buffers, user stylesheet), `DocumentFile.LoadAsync`
  (whole length in one call; was 1 MB chunks), `DocumentFile.ComputeDiskHashAsync`, `DocumentDataFiles.ReadTextAsync`
  (decoded inside the open before), `SessionStore.ProbeDisk` (hashed while streaming before).

## Measurements

`tests/Folio.Core.Tests/Watching/ReplaceRenameCollisionTests` (in the normal suite, about 10 s): a real `FileChangeMonitor`
watches a temp file; an "agent" saves by temp + `File.Move(overwrite: true)` and counts saves whose first rename attempt was
refused. Windows 11 26200, NTFS on SSD, Defender on, Debug build, other test classes running in parallel. Few events, so
the per-run numbers are noisy; ranges over the runs made.

| Scenario | Before (original code) | After |
| --- | --- | --- |
| Random pace (0-100 ms between saves), 1 KB, 150 saves | 2 blocked (1.3%) | 0 |
| Random pace, 10 MB, 150 saves | 29 blocked (19.3%) | 0 |
| Random pace, 10 MB, 30 saves (8 runs) | 4 to 7 blocked (13% to 23%) | 0 in 8 runs |
| Same, only the shorter read (no deferral), 3 runs | | 1 blocked (3.3%) each |
| Tight loop (no pause), 1 KB, 1,500 saves | 0 to 2 (0 to 0.13%) | 0 to 2 (0 to 0.13%) |
| Tight loop, 10 MB, 40 saves | 0 to 1 (0 to 2.5%) | 0 to 1 (0 to 2.5%) |
| Time the file is open per probe read, 1 KB (estimate) | 32 to 37 us | 35 to 46 us |
| Time the file is open per probe read, 10 MB (estimate) | 7.9 to 8.8 ms (the whole call) | 5.1 to 5.3 ms |
| Time the file is open per stat by path | 4 to 6 us | 4 to 7 us |

- The hold estimates race the operation in a tight loop against renames at random moments: refused share times the
  operation's period. Before, the engine also did two stats per probe (two more opens of 4 to 8 us each), not included in
  the "before" row. For 1 KB the open itself dominates (antivirus and filter drivers at open); the estimate is noise there.
  For 10 MB about 5 ms remain open for the read itself (from cache, plus whatever scanning happens at open); not reduced
  further.
- A continuous burst (tight loop) is still probed every 400 ms (`MaxDelay`) so the view stays live while an agent streams;
  each such probe can collide, which is the remaining 0.1% to 2.5%. Accepted: dropping the cap would freeze the view
  during a stream (SPEC 5.4 asks for live reload of streaming edits, rate-limited).
- Idle cost, computed from the hold times: before, a 10 MB file was read every 30 s (8 ms / 30 s, about 1 in 3,700 renames
  at a random moment); after, every 10 minutes at most (about 1 in 120,000). Stat polls: about 1 in 300,000.
- The test asserts that the monitor lands on the final content in every scenario, a bound of 25% blocked saves for the
  tight loop and 10% for the random pace (before: 13% to 23% for 10 MB). It prints the numbers to the test output.

## Consequences

- An agent's atomic save can still fail while Folio reads the file: at most one read per settled change, per open, per
  own save, and per 10 minutes idle, each held for tens of microseconds (small files) to milliseconds (10 MB). Agents should
  retry a refused rename (Node's graceful-fs does); Folio cannot remove the window. The docs now say so.
- Changes are reported up to `MaxDelay` later when a neighbouring file in the same folder is busy (for example a build log).
- A same-size rewrite with an unchanged time whose notification was lost is found within 10 minutes, not 30 s.
- Still read more than strictly needed (not changed here): the first probe after `WatchFile` reads the file just loaded
  (the known hash has no size and time to compare a stat against), and the re-probe after Folio's own save reads it again
  (`OnSelfSaveCompleted`). Both are one read per user action.
- **Outside Core, not fixed here:** the WPF image request filter (`AppPageLockdown.ServeDocumentFile`) hands an open
  `FileStream` to WebView2 as the response body, so an image stays open until WebView2 has consumed and disposed the
  stream; while it is open, an agent's rename over that image fails. Folio.App.Wpf is outside this task; filed as folio-64r
  (discovered from folio-53e) with the fix: read with `SharedFile.ReadUpTo(path, MaxFileBytes + 1)` and serve a
  `MemoryStream`.
- Not verified: network shares, WSL paths (a 9P server on the Linux side is not blocked by Windows handles), ReFS, other
  antivirus products, a slow disk.

## Alternatives considered

- **Directory-entry stat (`FindFirstFileExW`) for polling and around the probe:** collision-free, but blind to a file a
  process keeps open and writes (measured above); it would delay or miss live views of such writers.
- **Drop the `MaxDelay` cap during bursts:** fewer collisions in streams, but no view of a streaming agent until it stops.
- **Opportunistic locks (oplock break on the rename) or POSIX semantics on our side:** the blocking is about the renamer's
  semantics; Folio's handle cannot ask to be ignored. Not pursued.
- **No hash sweep at all:** a lost notification plus a same-size, same-time rewrite would never be found; SPEC 5.4 asks
  for size + time + hash polling. Kept, rare.

## References

- SPEC 5.3, 5.4; ARCHITECTURE 4.3, 4.4; ADR 0031, 0051, 0233, 0340, 0342.
- Beads folio-53e, folio-e33.1; CI run 48596821595 (the collision in `RapidBurst`).
- FindFirstFileExW: https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-findfirstfileexw ("On NTFS file
  systems, file attribute information may not be current at the time this function is called").
- `RandomAccess.Read`, `File.OpenHandle`, `File.GetLastWriteTimeUtc(SafeFileHandle)`: .NET 10 BCL, already used in Core
  (`DocumentFile`).

## Amendment 2026-12-12 (folio-64r)

The WPF image request filter item under Consequences is fixed (ADR 0813): document-folder images are read and closed
before the response is set, in the app and in the Explorer preview handler.

## Amendment 2026-12-16 (folio-s67)

`SharedFile.ReadUpToAsync` no longer reads on an asynchronous handle: each completion waited for a thread-pool thread with the
file still open, up to 1.35 s under load. It now opens, reads and closes in one stretch on one pool thread (ADR 0832).
`DocumentFile.LoadAsync` still reads asynchronously (folio-jj3).

## Amendment 2026-12-17 (folio-jj3)

`DocumentFile.LoadAsync` and the LaTeX PDF view's read no longer read on an asynchronous handle either: they open, read and close in
one stretch (a dedicated thread for documents, a pool thread for the PDF), so the pool's latency never holds a file open (ADR 0832
amendment of 2026-12-17).
