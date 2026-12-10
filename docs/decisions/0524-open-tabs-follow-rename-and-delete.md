# 0524. Open tabs follow a rename; a delete leaves them to the deleted-file notice

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

A file or folder renamed or deleted in the tree may be open in tabs, possibly with unsaved changes. Unsaved text must
never be lost (SPEC 5.3), and a tab must not save to the old path afterwards.

## Decision

- **Rename:** before moving, the workspace looks up every tab whose file is the item or lies under it (all windows). If
  one of them is busy (saving or loading), the rename is refused. The move runs while autosave is paused. Then each
  affected tab's paths are remapped (`WorkspaceFileOperations.MapMovedPath`), and `DocumentTabViewModel.FollowMove`
  updates the path, title and format and raises `DocumentChangeCause.Moved`. The buffer, dirty state, encoding, BOM and
  line endings are unchanged, and nothing is written. `Moved` is handled like `SavedAs`: the external-change watch is
  moved to the new path, the editor gets the new language and view mode, and the recent list records the new path.
- **Delete:** tabs are not closed. The change monitor reports the file as deleted and the existing M3 deleted-file
  notice applies, with the buffer kept. The confirmation says which tabs are affected and that unsaved changes are kept.

## Alternatives considered

- Closing the tabs on delete: loses unsaved text, or needs a second prompt.

## References

- SPEC 5.3, 5.4, 5.7; ADR 0348; Beads folio-y2u.1
