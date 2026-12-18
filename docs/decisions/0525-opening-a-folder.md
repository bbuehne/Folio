# 0525. Opening a folder: the window's workspace, or a new window

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

ADR 0181 made a folder target show "folders open in a later version" until M5. M5 has to decide where a folder opens when
it arrives from the command line, a second launch, Open Recent, the jump list or File > Open Folder.

## Decision

- `WindowViewModel.OpenDocumentAsync(folder)` opens it as the workspace of **this** window if the window has no folder or
  the same one. Otherwise it opens in a **new** window, so opening a folder never replaces the folder a window already
  shows. It returns `OpenStatus.Folder` with no tab; other targets in the same request continue.
- The folder goes into the recent folders (`RecentStore.AddFolder`); the recent files are not touched.
- File > Close Folder removes the sidebar and keeps the tabs. View > Sidebar hides and shows it.
- ADR 0181's notice and `FolderNotice` are removed.
- **Not yet:** restoring the workspace root with the session (the session schema is a shared contract) and an Open Recent
  Folders menu. Both are follow-ups in Beads.

## References

- SPEC 5.7, 5.9; ADR 0181; Beads folio-y2u.1

## Addendum (2026-12-18, folio-y2u.8): the workspace folder is restored with the session

- **Status of this addendum:** Accepted (revisit)

The session now stores each window's workspace folder and puts it back on start and after hot exit.

- **Data:** an optional `"workspaceRoot"` on each window object in `session.json` (`SessionWindow.WorkspaceRoot`, written from
  `WindowSnapshot.WorkspaceRoot`, which `SessionCoordinator` fills from `WindowViewModel.WorkspaceRoot`). `null` or absent means no
  folder. The schema version stays 1, as for the per-tab `"watchMode"` (folio-q81.1): older sessions have no field and load
  unchanged; an older Folio reading a newer file ignores the unknown field (SessionJson ignores unknown fields).
- **Invalid values:** a value that is not a string, is empty, or is not an absolute path is ignored with an `InvalidEntry`
  diagnostic; the window and its tabs are restored without a folder. The writer stores only absolute paths.
- **Missing folder:** `SessionStore.RestoreAsync` checks the folder (`Directory.Exists`, like `File.Exists` for tabs) and sets
  `WindowRestore.WorkspaceMissing`. The coordinator adds a notice in the same form as a missing file ("The folder "X" no longer
  exists, so it was not reopened in its window. If the folder was moved, open it from its new place." plus the full path on its
  own line) and the window opens without a workspace. Other windows are not affected. A folder that disappears between the check
  and the open gives a "could not be reopened" notice instead of an exception.
- **Restore does not touch Recent Folders:** putting back a folder that was already open is not a new "open"
  (`WindowViewModel.OpenFolderAsync(folder, recordRecent: false)`). The tree is listed after every window exists.
- **Unchanged:** tab tear-off and New Window do not carry the folder (the new window has none; the source keeps it). A crash
  flush still skips a snapshot with no tab at all (ADR 0800), so a window with a folder and no tab is only saved by a normal write.

### Platforms

- **Logic:** Core (`SessionJson`, `SessionStore`: read, write, existence check) and ViewModels (`SessionCoordinator`: snapshot and
  restore). The shell only draws the restored sidebar.
- **Platform services:** none new; the folder tree's existing watcher (behind `WatchFolder`) starts when the folder reopens.
- **macOS:** same; the path is whatever the OS gave (`/Users/...`).
- **iOS companion (iPhone, iPad):** desktop only (no folder watching); the companion has no workspace and ignores the field.
- **Data and protocol:** JSON, schema 1 with an optional field. The path is stored as the absolute path the OS gave, case kept
  and not normalized, exactly as tab paths are stored. Comparison with other paths goes through `WindowViewModel.PathsEqual`
  (case-insensitive today, part of the path-comparison audit before the macOS port, ADR 0842). No Windows-only types are stored.
  A session moved between machines or platforms with a path that is not absolute there (for example a Windows path read on
  macOS) is ignored with a diagnostic, not misread.
- **Web layer:** not involved.
- **Linux (later):** same as macOS; case-sensitive folder names are kept as stored.

## Addendum (2026-12-18, folio-y2u.9): recent folders in File > Open Recent and on the jump list

- **Status of this addendum:** Accepted (revisit)

- **Menu:** the recent folders are a **section of the existing File > Open Recent submenu** (separator, a disabled "Recent folders"
  heading, then one item per folder), not a second submenu. Reason: the File menu has no free access key for another submenu, and
  the submenu is already where the files are. The folder items have no digit access keys (1 to 9 belong to the files); they are
  reached with the arrow keys. Items show the full path (underscores doubled so they are not access keys); each has the automation
  id `RecentFolder_{i}` and the accessible name "Folder {path}"; the heading is `RecentFolder_Heading`. The section is absent when
  there are no folders. The list is the Core store's order (pinned first, then newest first) and its limit (10, ADR 0058).
- **Open:** command `workspace.openRecentFolder` (argument: the path) goes through `AppViewModel.OpenPathsAsync`, so
  `WindowViewModel.OpenDocumentAsync` and this ADR's rule apply: the most recent window if it has no folder or the same one,
  otherwise a new window.
- **Missing folder:** a clicked folder that no longer exists shows "Folder not found ... Remove it from the recent folders?" with a
  Remove button; Remove drops it from the list, Cancel keeps it. Nothing opens. (A missing recent *file* shows an error dialog and
  is not offered for removal; start-up pruning, ADR 0182, removes gone files and folders alike. Giving the file the same offer is
  a separate decision.)
- **No "Clear recent folders" entry:** Open Recent has no "Clear" entry for files either, so none was added for folders.
  `RecentStore.Clear` exists and is tested; a menu entry for both lists is a follow-up if wanted.
- **Jump list:** already built in folio-y2u.1 (ADR 0184): a "Recent folders" category (at least three slots kept for folders),
  items launch `Folio.exe -- "folder"`, which the command line treats as a target like a file. No change was needed here.

### Platforms

- **Logic:** ViewModels (`AppViewModel.RecentFolders`, the command); Core owns the list. The shell only builds menu items.
- **Platform services:** the Windows jump list stays behind `IJumpListSink`.
- **macOS:** the same list would feed File > Open Recent and the Dock menu's recent items (ADR 0842); Finder's "Open With" and
  folder drops arrive as paths on the same open request.
- **iOS companion (iPhone, iPad):** not applicable (no workspace folders).
- **Data and protocol:** unchanged (`recent.json`, ADR 0058).
- **Web layer:** not involved.
