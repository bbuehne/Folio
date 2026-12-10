# 0542. Quick Open without a folder: recent files and Open Folder

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

Ctrl+P in a window that has no workspace folder has nothing to index.

## Decision

- The box still opens. The footer says "No folder is open. Showing recently opened files; open a folder to search its
  files." The list is the app's recent files (newest first), fuzzy-filtered by the typed query against the full path, and
  an **Open Folder...** button runs `workspace.openFolder`. With no recent files the footer says so.
- With a folder and a blank query the list is the recently opened files that are inside the folder (newest first), then the
  other files in index order, capped at 100.
- The command is disabled only when the shell has not attached a window or no document window exists.

## References

- SPEC 5.7; ADR 0541; Beads folio-y2u.3
