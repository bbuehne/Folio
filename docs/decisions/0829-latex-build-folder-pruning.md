# 0829. Old LaTeX build folders are pruned at startup

- **Status:** Accepted (revisit)
- **Date:** 2026-12-16
- **Task:** folio-06s.1
- **Builds on:** [ADR 0202](0202-latex-compile-service.md) (build folders, `build.lock`), [ADR 0182](0182-prune-recent-list-after-first-paint.md)
  (startup work after the first paint)

## Context

`TectonicCompiler` keeps one folder per root document ever compiled, `Cache\Tectonic\builds\<stem>-<16 hex>\` with `staging\`,
`out\`, `deps.mk` and a per-root `build.lock` (ADR 0202). Nothing removed them except uninstall. The folders are Folio's own
regenerable cache, but deleting in a folder Folio does not own, or under a running compile, would be a serious bug.

Measured on NTFS here (2026-12-16): overwriting `out\doc.pdf` changes neither `out\`'s nor the build folder's LastWriteTime;
opening `build.lock` (OpenOrCreate, no write) does not change its time; only adding or removing an entry updates the time of
the folder that directly contains it. So the folder's own time is not a "used" signal.

## Decision

1. **"Used" signal.** The compiler sets the write time of a `last-used` file in the build folder on every compile, while it
   holds `build.lock`, with its injected clock. A compile runs whenever a `.tex` tab's rendered view opens, on save and on a
   dependency change, so this covers "opened" too. The pruner takes the newest of that stamp and the write times of every file
   and subfolder below the build folder (links counted as the link itself), leaving out `build.lock` (taking the lock may
   create it) and the folder's own time. Folders from before the stamp existed are judged by their files.
2. **N = 30 days** (`LatexBuildPruneOptions.MaxAge`). A build folder holds only the last good PDF, SyncTeX and log; losing it
   costs one recompile. 30 days keeps everything from the current month of work and still bounds growth. Not a setting.
3. **When.** Once per start, on the thread pool, from the same `ApplicationIdle` callback that starts the recent-list pruner
   (ADR 0182) and the framework-image warm-up (ADR 0816), so it never delays first paint. Cancelled at exit (checked between
   folders) with a bounded 5 s wait. No idle-time pruning while running: a session long enough for a folder to age 30 days
   while unused is rare, and the next start handles it.
4. **Safety rules.**
   - Only direct children of `builds` whose name matches `^([A-Za-z0-9_-]{1,40}-)?[0-9a-f]{16}$` (what `BuildDirectoryFor`
     can produce) and whose full path's parent is the resolved `builds` path. Files, other names, `bin\` and `cache\` are
     never touched.
   - `builds` itself being a reparse point: nothing is pruned (logged). A reparse point directly in `builds` is ignored
     (never followed, never deleted). Inside a build folder a junction or symbolic link is deleted as the link only
     (`RemoveDirectory`/`DeleteFile` on the link); nothing below it is enumerated and its attributes are not changed.
   - Root documents open in a tab now (`LatexBuildService.OpenRootPaths()` mapped through `BuildDirectoryFor`) are kept
     however old; asked again under the lock just before deleting.
   - `build.lock` is taken non-blocking with the compiler's own `CacheFileLock.TryAcquire`; held elsewhere means skip. Under
     the lock the age is checked again (a compile may just have finished), then everything except the lock file is deleted.
     The lock file and the then-empty folder are deleted after release (an open handle without delete sharing cannot be
     deleted). A compile that takes the lock in that gap keeps the folder: the lock file delete fails and the folder stays.
   - `CacheFileLock.AcquireAsync` now recreates the folder on every attempt, so a compile that was waiting on the lock while
     the pruner removed the folder recreates it instead of polling a folder that no longer exists.
5. **Read-only and hidden files** in a build folder are ours: the read-only attribute is cleared and the file deleted.
   Enumeration includes hidden and system entries.
6. **Partial failure** (a PDF open in a viewer without delete sharing, antivirus): the entry is counted, the rest of that
   folder and the other folders are still deleted, the folder is retried next start. No exception leaves `StartAsync`; the
   result (removed, recent, open, busy, failed, ignored) is logged as counts, paths only as hashes (ADR 0055).
7. **No size cap.** Folders are small (one PDF each) and the age rule bounds them; a byte cap would need a size walk of every
   folder per start for little gain. Revisit if a user reports a large `builds` folder.

## Consequences

- Reopening a document not compiled for 30 days rebuilds its PDF from scratch (the view shows the build progress as for a
  first open). The TeX package cache (`cache\`) is kept, so no downloads.
- Tests: `tests/Folio.Core.Tests/Latex/LatexBuildFolderPrunerTests.cs` (temp data dir, fake clock, real junctions via
  `mklink /J`, a real lock and a real exclusive handle).

## Alternatives considered

- **Folder LastWriteTime:** not updated by writes below it (measured above).
- **`build.lock`'s write time:** opening the lock does not write it; writing into the lock file would change a file whose only
  job is to be held.
- **Pruning when the build service is idle:** more moving parts (timers, races with the next open) for a rare case.
