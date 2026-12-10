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
