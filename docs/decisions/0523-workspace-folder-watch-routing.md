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
  Resolved by the folio-844 addendum below.

## Addendum 2026-12-18 (folio-844): the skipped folder itself is an entry

- **Status:** Accepted (revisit)

### Context

The exclude predicate of the workspace watch (`node_modules`, `.git`, `bin`, `obj` by name) dropped the matching path itself, not
only what is inside it, and the watch's listing left such folders out. So `npm install` creating `node_modules`, or
`rm -rf node_modules`, was never reported: the tree's row appeared or went only when something else re-listed the parent, or on
Refresh. The tree itself has always shown these folders (dimmed, `IsIgnored`) once listed.

### Decision

- **Core:** the predicate now means "do not look inside". `ChangeMonitorEngine` drops an event only when a folder *between* the path
  and the root matches (`IsInsideSkipped`); the matching folder is an entry of its parent like any other, so its creation, deletion
  and rename are reported, as one `FolderEntryChange` each (`IsDirectory = true`, not `ChildrenOnly`). Its contents are still dropped
  on arrival, never stat'ed and never listed.
- `IFileSystemAccess.EnumerateTree` gained a `doNotDescend` predicate: a folder it matches is an entry of the listing but is not opened.
  The watch's rescans and subtree listings pass the skipped names there (and Folio's scratch files as `exclude`, as before). A subtree
  added under a skipped name (a folder renamed to `node_modules`) is not listed; a skipped folder renamed to an ordinary name is
  listed under its new name, as any new folder is.
- A storm inside `node_modules` costs what it did after folio-y2u.10 plus, per coalesced burst, at most one stat of `node_modules`
  itself (Windows reports the folder's own write time changing as children are added); a folder's time change is not an event.
- Listing failures (folio-pfn) are unchanged: a parent that cannot be listed keeps its known `node_modules` entry. A skipped folder
  is never opened, so it can never be "unlisted" or relisted with the backoff.
- Side effect, intended: a *file* named `bin` or `obj` is now reported like any file. The tree has always skipped these names only for
  folders (`WorkspaceTreeLister`), so the watch now agrees with it.
- **ViewModels:** no change of logic was needed. The event re-lists the parent if it is loaded, so the row appears or goes (dimmed,
  as after a Refresh). An expanded skipped folder that is deleted loses its row, and with it its children-only watch
  (`SyncChildWatches` runs when rows are removed); the parent re-list that the folio-844 issue proposed for a children-only watch
  finding its folder gone is not needed, since the workspace watch now reports it.
- **Activity feed: ignores these events** (ADR 0835), rather than listing the folder once. The feed lists files only, never folders,
  and never anything inside a skipped folder, so a `node_modules` row would be the one folder row in the feed and would announce
  every `npm install` in the middle of the agent's edits. It needs no code: a created folder is not a row, a deleted skipped folder
  has no rows under it, and rows of a folder renamed to a skipped name leave the feed (`MoveRowsUnder` drops rows whose new path
  the feed excludes). Before folio-844 that rename was reported as the old folder's deletion, so those rows showed as deleted.
- Quick Open's index is invalidated by these events as by any folder event (one rebuild per `npm install`); its list does not
  change for a created or deleted skipped folder. Not optimised: one rebuild per such event is cheap next to the install.

### Platforms

- Logic is in Core (`ChangeMonitorEngine`, `PhysicalFileSystemAccess.EnumerateTree`); no new platform service.
- **Windows:** the recursive `ReadDirectoryChangesW` watcher already delivers the folder's own events; only the engine's filter
  changed.
- **macOS (ADR 0842):** FSEvents reports the folder's own creation and removal like any path; the same filter applies. Design note,
  not built or tested.
- **Linux (later):** with inotify the folder's own create/delete arrives on its parent's watch, which exists; the requirement from
  the folio-y2u.10 addendum stands (the recursive watcher must not add watches below skipped folders), and the `doNotDescend`
  predicate is the natural place to give it. Design note, not built or tested.
- **iOS companion:** no folder watching (ADR 0842); not applicable.
- No stored data and no protocol change.
