# 0858. Files are watched per drive or share, so a place that does not answer holds up only its own files

- **Status:** Accepted (revisit)
- **Date:** 2026-12-21
- **Task:** folio-5xd.3

## Context

The change monitor (ADR 0340) made every file system call on one loop. On Windows a call on an unreachable share returns only when the
network gives up, typically after 20 s or more, and it cannot be cancelled. During that time no other file was looked at, and disposing
the monitor (closing Folio) waited for the call.

## Decision

- **One lane per place.** A place is a drive or a share, taken from the path's text (`PathPolicy.PlaceOf`); `\\?\` forms count as the plain
  ones. Each place that something is watched on gets a `WatchLane`: a queue, the unchanged `ChangeMonitorEngine`, and one thread of its own
  that makes every file system call there (stat, read, listing, link lookup, starting and stopping watchers). `FileChangeMonitor` only sends
  each command to the right lane, so its public members still touch no disk.
- **Thread bound.** One thread, and so at most one waiting call, per place and monitor. Folio has three monitors (documents, LaTeX files,
  files a page loaded), so at most three per place. They are not pool threads. A lane stays until the monitor is disposed: a share that is closed and
  opened again while a call still waits gets no second thread. A share reached under two names (a mapped drive and its UNC path) is two places.
- **Links.** The lane named by the path reads the links on the way, from the root down, and stops at the first that leads to another place
  (`LinkPlaces`); it never opens anything behind it. The watch, and everything said about that path later, is passed to the other place's
  lane. In a watched folder, a link to another place is an entry that is not looked into.
- **Not watched.** When one call takes longer than 10 s (`PlaceSilentAfter`; a listing that keeps finding entries counts as moving), the monitor sends
  `FilesWatchingChanged(files, IsWatching: false)`; a file opened there later is told at once. The first definite result ends it with
  `IsWatching: true`, and changes made meanwhile follow. A call that fails is no answer, because that is how the network's timeout ends.
  A new event was needed: `WatchingStateChanged` speaks for every file, and `Unreadable` claims that the file changed.
- **Never deleted by silence.** A waiting call reports nothing about the file; a failed one is `Unknown` or unreadable (ADR 0340, folio-dhs), as before.
- **Disposal** waits at most 500 ms (`StopTimeout`). A call still running is left behind: `Events` is already complete, the owner's exclude callback is not
  called any more, and when the call returns the lane disposes its watchers and its thread ends without an exception.
- **Unchanged:** the engine's rules per file, self-save suppression, and restart after a failure (folio-yzu.4), which now happens per lane.
  `WatchingStateChanged(false)` goes out when the first lane keeps failing, and `(true)` when none does any more.
- **Order:** events of one place stay in order. Events of different places had no meaningful order and have none now.
- `PathPolicy.Normalize` does not expand short names (`PROGRA~1`) in UNC paths: `Path.GetFullPath` asks the share for the long name, on the caller's thread.

## Consequences

- Local files and other shares are watched while a share is gone, and Folio's monitors close in time.
- An idle place costs a waiting thread.
- The tab of such a file says "Not watching" (`ExternalChangeService`, ViewModels). When a change must be compared with the disk before it is handled (ADR 0853), only later changes of that file wait for the read.
- Limits: a link made or changed after the watch began is not followed to another lane; `Normalize` may still ask the disk for a path with `~` on a mapped
  drive; a drive letter that is gone still counts as "not found", so its files are reported as deleted, as before.
- Not verified on a real unreachable share: the tests block a fake file system on a gate. Whether Windows lets the process exit
  while a thread is inside a network call was not tested.

## Platforms

- **Logic:** Core (`WatchLane`, `PlaceCalls`, `LinkPlaces`, `FileChangeMonitor`).
- **Platform services:** file watching and listing, behind `IFileSystemAccess` and `IDirectoryWatcherFactory` as before; `IFileSystemAccess` gained
  `LeavesPlace` and `StatEntry`.
- **macOS:** the places are each mounted volume (`/Volumes/name`), each computer below an automatic mount (`/net/server`), and `/` for the rest
  (`MacPlaces.VolumeOf`). Taken from the path's text, as on Windows, so no call can wait for it. Limits: a volume mounted anywhere else counts
  as part of `/`; not verified with a real network volume. Everything else is the same.
- **iOS companion:** desktop only; it shows what the desktop reports.
- **Data and protocol:** nothing stored or sent; `FilesWatchingChanged` is an in-process event with full paths.
- **Web layer:** not affected.
- **Linux (later):** as macOS (`/mnt`, `/media`, automounts); NFS calls block in the same way.

## Alternatives considered

- **A time limit around every call on the pool:** each retry of a call that hangs would take another pool thread, or need the same bookkeeping per place.
- **One thread per file:** no bound on threads.
- **Skipping network paths while one hangs:** needs the same knowledge of places, and still blocks the loop for the first call.

## References

- SPEC 5.4, ARCHITECTURE 4.4; ADR 0340, 0341, 0342, 0838; folio-5xd.3, folio-yzu.4.
- `UnreachablePlaceTests`, `WatchPlaceTests`, `PhysicalFileSystemAccessTests.ALinkToAShare_*`.
