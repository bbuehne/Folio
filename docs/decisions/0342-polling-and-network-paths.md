# 0342. Polling fallback and poll-only network and WSL paths

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.1

## Context

SPEC 5.4 asks for "a periodic polling fallback (mtime + size + hash) so nothing is ever missed" and says network and WSL
paths fall back to polling. `FileSystemWatcher` on SMB shares depends on the server and silently misses events when the
connection drops; on `\\wsl$` / `\\wsl.localhost` (the 9P file server) change notifications are not reliable.

## Decision

- **Every watched file is polled**, also when it has a working watcher: a stat (exists, size, last write time) every 2 s
  (`LocalPollInterval`). A difference from the known values schedules a probe (read + hash), and the hash decides.
  A poll never pre-empts a probe that is already scheduled (debounce, delete confirmation, read backoff).
- **Hash sweep:** every file up to 16 MB is read and hashed at least every 30 s (`HashSweepInterval`,
  `HashSweepMaxBytes`), which catches a same-size rewrite inside the file system's time resolution.
- **Poll-only paths** get no watcher and are stat'ed every 1 s (`PollOnlyInterval`): UNC paths (`\\server\share`,
  `\\?\UNC\`), which include `\\wsl$` and `\\wsl.localhost`, and drive letters whose `DriveInfo.DriveType` is `Network`
  (`PathPolicy.IsPollOnly`). Paths whose watcher could not be started are polled at the same rate until a retry (every
  5 s) succeeds.
- **Folders** are rescanned every 30 s with a watcher and every 5 s on poll-only paths.

## Consequences

- Worst-case detection without any notification: about 2 s for local files (1 s plus debounce on network), 30 s for a
  same-size same-time rewrite, 30 s for folder entries.
- The cost is one stat per watched file per second or two, and one read per file every 30 s; fine for tens of open
  files. Over a slow network the 1 s stat may be noticeable; M8 should measure.
- A file larger than 16 MB whose size and time stay the same while its content changes is not detected without a
  notification. Accepted: such writes are not a pattern agents use.
- `DriveInfo` for a disconnected mapped drive may report `NoRootDirectory`; such a path is then treated as local, its
  watcher fails to start and it is polled at the poll-only rate anyway.
