# 0061. Pruning: explicit, off the caller's thread, "unknown" keeps the entry

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

Recent entries go stale (deleted, moved, drive unplugged). Checking existence on a UNC path or a disconnected
mapped drive can block for many seconds in `File.Exists`, which has no timeout or cancellation. Removing a
perfectly good entry because the VPN was down for a moment would be worse than showing a dead one.

## Decision

- Nothing prunes implicitly. The shell calls `RecentStore.PruneAsync(ct)` when it wants it (for example when the
  File menu opens, or at startup); it returns the number of entries removed.
- Each check runs through an injectable `RecentExistenceCheck` (default: `File.Exists` or `Directory.Exists` on a
  thread-pool thread, chosen by list kind). Up to `PruneParallelism` (8) checks run at once and each gets
  `PruneTimeout` (2 s), so N dead shares cost about N/8 timeouts, not N.
- Outcomes: `true` keep; `false` remove; timeout, exception (I/O, permission or a faulty check) is "unknown" and
  keeps the entry. A timed-out check's token is cancelled and its eventual result or fault is observed and ignored.
  `File.Exists` itself cannot be cancelled, so an abandoned default check can occupy a thread-pool thread until the OS
  gives up; the parallelism cap bounds this to one batch per prune.
- Removal is applied once at the end, under the lock, by path; an entry added in the meantime is untouched.
  Cancelling the token throws `OperationCanceledException` and applies nothing.
- `File.Exists`/`Directory.Exists` return false for "access denied" as well as "not found", so an entry in a folder the
  user lost access to is pruned. Accepted: it is not openable either.

## Consequences

- The File menu can open instantly and prune in the background, then refresh from `Changed`.
- `Changed` from a prune fires on a thread-pool thread.

## Alternatives considered

- **Prune on every read:** blocks the UI on slow paths.
- **Remove on timeout:** loses entries to transient network trouble.

## References

- ADR 0058 to 0060; SPEC 5.1; Beads folio-72m.3
- Task.WaitAsync(TimeSpan, TimeProvider, CancellationToken): https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task.waitasync
