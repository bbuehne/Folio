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
