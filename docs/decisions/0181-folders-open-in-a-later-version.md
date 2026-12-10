# 0181. A folder on the command line says folders open in a later version

- **Status:** Superseded by [0525](0525-opening-a-folder.md) (M5, folio-y2u.1: a folder opens as the window's workspace)
- **Date:** 2026-12-09

## Context

SPEC 5.7 puts Open Folder (tree, Quick Open, Find in Files) in M5. Until then a folder target (command line, second
launch, Open Recent, jump list) has nothing to open. It was reported by a shell-only dialog and, from other entry points,
failed like an unreadable file.

## Decision

- `WindowViewModel.OpenDocumentAsync` recognises a directory, shows "Folders open in a later version" with the path, and
  returns `OpenStatus.Folder`. No tab, no recent entry, other targets continue. `PrimaryShell` passes all targets through
  `AppViewModel.OpenPathsAsync` instead of splitting them, so every entry point behaves the same.
- M5 replaces the notice with the workspace.

## Alternatives considered

- Opening the folder's files as tabs: surprising, and unbounded.

## References

- SPEC 5.7, 5.9; Beads folio-72m.21
