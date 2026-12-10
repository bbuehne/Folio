# 0521. Workspace file operations never overwrite

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

The tree offers New File, New Folder and Rename (SPEC 5.7). Each can collide with an existing entry, which an agent may
have just written. SPEC 5.3 forbids altering a user file except on an explicit save.

## Decision

- `Folio.Core.Workspace.WorkspaceFileOperations` does all three; the view model only asks for a name and reports errors.
- `ValidateName` refuses empty names, `.` and `..`, path separators, invalid or control characters, a trailing space or
  dot, names over 255 characters, and reserved device names (`CON`, `NUL`, `COM1`, ... also with an extension). The
  prompt shows the reason and disables OK while the name fails.
- New File uses `FileMode.CreateNew` (atomic "create only if absent"); a folder of the same name is refused too.
- New Folder refuses any existing file or folder of that name.
- Rename stays in the same folder and uses `File.Move(overwrite: false)` / `Directory.Move`, which fail when the target
  exists. A case-only rename (`a.md` to `A.md`) is allowed. Renaming to the same name does nothing.
- A refused operation changes nothing on disk and shows the error.

## Alternatives considered

- Checking for existence first and then moving: there is a gap in which another program can create the target.

## References

- SPEC 5.3, 5.7; Beads folio-y2u.1
