# 0182. Prune the recent list after first paint, on the thread pool

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

`RecentStore.PruneAsync` removes entries whose file is gone, with a per-path timeout so a dead share keeps its entry
(ADR 0058). Nothing called it.

## Decision

`PrimaryShell` queues `RecentPruner.StartAsync` at `DispatcherPriority.ApplicationIdle` after startup, so the first
window paints first. It runs in `Task.Run`, never faults (cancel, disposed store and errors end with 0, errors logged),
is cancelled at exit and awaited for at most 5 s. The store's `Changed` event already marshals to the UI thread.

## References

- ADR 0058; Beads folio-72m.21
