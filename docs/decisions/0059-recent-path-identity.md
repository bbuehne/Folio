# 0059. Recent path identity: normalized, case-insensitive, no disk access

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

The same file arrives as `C:\Docs\a.md`, `c:\docs\A.MD`, `C:/Docs/a.md`, `\\?\C:\Docs\a.md`, from a
command line, a drag and drop, a dialog or a jump list. They must be one entry. Windows file systems are
case-insensitive by default but case-preserving.

## Decision

`RecentPath.Normalize` (used by every `RecentStore` entry point):

- Requires a fully qualified path (`Path.IsPathFullyQualified`); empty, relative, rooted-without-drive and
  drive-relative (`C:a.md`) paths throw `ArgumentException` from `Add` (`Remove`, `Contains`, `SetPinned`
  return false instead).
- `/` becomes `\`. `\\?\C:\...` loses the prefix; `\\?\UNC\srv\share\...` becomes `\\srv\share\...`. Other
  `\\?\` forms (for example `\\?\Volume{guid}\...`) are kept unchanged.
- `Path.GetFullPath` resolves `.` and `..`. Long paths (over 260 characters) work on .NET 10.
- Trailing separators are removed except on a root (`C:\`, and `\\srv\share` which has none).
- Identity is `StringComparison.OrdinalIgnoreCase` on the normalized string. The stored path keeps the
  casing of the most recent add, which is what the menu shows. No disk access, so no canonical-casing lookup,
  short-name (8.3) expansion, symlink or mapped-drive resolution: `Z:\a.md` and its UNC form are different entries.

## Consequences

- Cheap, deterministic, testable without a disk.
- Two spellings that only the file system can equate (8.3 names, junctions, subst drives) stay separate entries.
  Pruning will not merge them either. Acceptable; revisit if users report duplicates.
- Callers must pass absolute paths. The open pipeline already has them.

## Alternatives considered

- **Resolve through the file system (GetFinalPathNameByHandle):** touches the disk, can hang on dead shares, and
  fails for missing files.
- **Case-sensitive identity:** produces visible duplicates on Windows.

## References

- ARCHITECTURE 8; Beads folio-72m.3
- Path.IsPathFullyQualified / GetFullPath: https://learn.microsoft.com/en-us/dotnet/api/system.io.path.getfullpath
- Win32 path forms: https://learn.microsoft.com/en-us/windows/win32/fileio/naming-a-file
