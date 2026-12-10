# 0523. Live tree updates: one folder watch per workspace, routed by root

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

The tree must update live as agents create, rename and delete files (SPEC 5.4, 5.7). Core's `FileChangeMonitor` already
had `WatchFolder` with `FolderEntryChange` events on its single event channel, which `ExternalChangeService` reads.

## Decision

- `IFolderChangeSource` exposes `WatchFolder(root, exclude)`; `FileChangeMonitor` implements it. Each workspace holds one
  watch while it is open. The `exclude` predicate is the always-skipped folder names (`node_modules`, `.git`, `bin`,
  `obj`).
- `ExternalChangeService` raises `FolderChanged` on the UI thread (it used to drop folder events). `AppViewModel` routes
  each event to the window whose workspace root equals the event's root (`PathPolicy.Normalize`).
- The workspace re-lists only the changed entry's parent folder, and only if that folder is loaded. Changes are
  coalesced: folders changed during a listing are listed once more afterwards. Rows are kept and reordered in place,
  so expansion and selection survive. A changed `.gitignore` or `.git/info/exclude` drops the cached rules and
  re-lists every loaded folder.
- **Limitation:** folders in the skipped list are not watched, so an expanded `node_modules` does not update live
  (Refresh does). Follow-up in Beads.

## References

- SPEC 5.4, 5.7; ADR 0348; Beads folio-y2u.1
