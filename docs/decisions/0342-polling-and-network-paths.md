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

## Amendment 2026-12-10 (folio-53e): stat-only polling, a rare hash sweep

Every read of a watched file can make another program's rename over it fail on Windows (ADR 0375). The 30 s sweep read every
watched file up to 16 MB twice a minute even when nothing changed (for 10 MB about 8 ms open per sweep, about 1 in 3,700
renames at a random moment). Now:

- The stat poll is unchanged (2 s; 1 s on poll-only paths) and stays a stat by path: it opens the file for a few
  microseconds (about 3 in a million renames). A directory-entry query would not open it, but on NTFS it does not show the
  writes of a process that keeps the file open (measured, ADR 0375). Only a size or time difference leads to a read.
- **Hash sweep:** `HashSweepInterval` is 10 minutes (was 30 s) and every probe restarts it, so a file read because of a
  change is not swept again for 10 minutes; an idle file is read at most every 10 minutes. `HashSweepMaxBytes` stays 16 MB.
  It is kept, rare, for the case it exists for: a notification was lost and the rewrite kept size and time (same size
  within the file system's time resolution: NTFS records the coarse system time, FAT 2 s), or a hard link was written
  through another name. Such a rewrite is now found within 10 minutes instead of 30 s.
- Consequence update: worst-case detection without any notification stays about 2 s for local files with a size or time
  change; 10 minutes (was 30 s) for a same-size same-time rewrite.

## Amendment 2026-12-23 (folio-kgc.17): network volumes of a Mac

macOS reports what this computer changes on a network volume; a change made by another computer may not be reported. So such a volume is
poll-only, as a mapped drive letter is on Windows.

- A path belongs to the volume mounted closest above it; it is poll-only when the system does not call that volume local, or when it is
  below an automatic mount (`/net`, `/home`, `/Network`).
- `MacVolumes` reads the system's table of mounted volumes (`getfsstat` with `MNT_NOWAIT`). That contacts no server, so a server that is gone
  holds nothing up. Other file systems that do not call themselves local (some that run in a program of their own) are polled too: slower to
  notice a change, but none is missed.
- macOS keeps what it knows about a file for a while. On a WebDAV volume served by the same Mac it showed another computer's change only after
  58 s, and Folio cannot see it earlier. SMB and NFS were not tried.
- What asks for "a drive of this computer" (git status, issue lists: ADR 0873, 0882) now leaves network volumes of a Mac alone, as on Windows.
- A symbolic link that leads to a network volume is judged by where the link is, as a junction is on Windows.
- A volume mounted while a file below its folder is already watched is noticed when the file is watched anew.
