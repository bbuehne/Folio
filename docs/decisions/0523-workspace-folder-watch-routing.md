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
  (Refresh does). Follow-up in Beads. Resolved by the folio-y2u.10 addendum below.

## References

- SPEC 5.4, 5.7; ADR 0348; Beads folio-y2u.1

## Addendum 2026-12-18 (folio-y2u.10): live updates inside an expanded skipped folder

- **Status:** Accepted (revisit)

### Context

The limitation above: an expanded `node_modules`, `.git`, `bin` or `obj` did not update until Refresh. Two options: (a) a
separate watch while such a folder is expanded, or (b) stop dropping the workspace watch's events for folders the tree has listed.

### Decision

Option (a), a **children-only** watch per expanded skipped folder:

- Core: `IFolderChangeSource.WatchFolderChildren(folder)` (`FileChangeMonitor`). One non-recursive watcher (shared with file watches
  in that folder), a listing of that one folder (`EnumerateTree(..., recursive: false)`), and events only for entries whose parent
  is the folder. A created child folder is not looked into. Events carry `FolderEntryChange.ChildrenOnly = true` and `Root` = the
  watched folder. The pfn/dhs rules apply unchanged: a failed listing keeps what was known and is listed again with the read
  backoff; a failed stat is not a deletion.
- Storms are bounded: names are coalesced per path as before (quiet period, `MaxDelay`), and past
  `FileChangeMonitorOptions.MaxPendingChildChanges` (256) names in one burst the watch stops remembering names and lists the folder
  once when the burst is due. Changes below the direct children are dropped on arrival (never stat'ed or listed).
- The workspace watch now drops events under its excluded folders on arrival too (`Touch` checks the exclude predicate), so an
  `npm install` no longer fills its pending set with names that were only discarded at processing time.
- ViewModels: `WorkspaceViewModel` keeps one children-only watch per skipped folder (or folder inside one) that is expanded **and
  visible** (every folder above it expanded). Collapsing it or a folder above it, the row disappearing, or the window's folder
  changing (`Dispose`) stops the watch; a watch that starts again for a folder listed earlier re-lists it, since nothing watched it
  meanwhile. Events re-list the folder through the same coalescing path as workspace events (folio-fk3 retry rules apply).
- Routing: `AppViewModel` sends a `ChildrenOnly` event only to the workspace that holds that watch (`WatchesChildrenOf`), never to
  the activity feed, and not to a workspace whose root happens to equal the folder.
- **Activity feed: unchanged, it ignores the skipped folders** (ADR 0835). An `npm install` or a `git` operation would bury the
  agent's edits under hundreds of rows, and the feed already filters paths with a skipped segment; the events are not routed to it
  at all, so it costs nothing either.

Why not (b): the workspace watch is recursive, so on Windows the events already arrive, but keeping them means remembering and
stat'ing every name of a storm under `node_modules` (the folder's whole subtree, not just what the tree shows), and the workspace
snapshot would have to grow by the listed folders, with the exclude predicate becoming mutable state shared between the UI thread
and the monitor loop. (a) costs one watcher and one single-folder listing per expanded folder, which follows what the user has open,
not the size of the folder; and on platforms without recursive notification (below) it is the only option that does not mean
watching the whole skipped tree.

### Platforms

- Logic lives in Core (`ChangeMonitorEngine`) and ViewModels (`WorkspaceViewModel`); the only platform service is the directory
  watcher behind `IDirectoryWatcherFactory`.
- **Windows:** `ReadDirectoryChangesW` (FileSystemWatcher) with `IncludeSubdirectories = false`; the workspace's recursive watcher
  delivers the same events too, which the engine routes by path, so a dead child watcher still leaves the tree updated.
- **macOS (ADR 0842):** FSEvents streams are recursive by nature; a per-folder stream is fine (streams are cheap), and the engine's
  parent check discards the deeper events. FSEvents coalesces by itself, so the storm limit matters less.
- **Linux (later):** inotify is per directory, and the system limit (`fs.inotify.max_user_watches`, often 8192 to 65536) is
  shared by every process. A children-only watch costs one inotify watch, which is cheap; the problem is the *workspace's*
  recursive watch, which .NET implements by adding one watch per subdirectory, including inside `node_modules`. A Linux port must
  give the recursive watcher the exclude predicate (no watches below skipped folders) before this design is used there; then the
  number of watches is the workspace's non-skipped folders plus the expanded skipped ones.
- **iOS companion:** no folder watching (ADR 0842); not applicable.
- The macOS and Linux notes are design notes: nothing was built or tested there.
- No stored data, no protocol change; `FolderEntryChange.ChildrenOnly` is in-process only.

### Not done

- The workspace watch still never reports a skipped folder itself appearing or disappearing (for example `npm install` creating
  `node_modules` at the root): the exclude predicate drops the folder, not only its contents. Pre-existing; Beads folio-844.