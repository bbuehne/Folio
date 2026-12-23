# 0870. Saves and renames on macOS use the system's exchange and exclusive rename

- **Status:** Accepted (revisit)
- **Date:** 2026-12-23
- **Task:** folio-kgc.2, folio-kgc.14
- **Builds on:** [ADR 0031](0031-save-replace-strategy.md) (atomic save), [ADR 0853](0853-a-save-never-destroys-a-version-it-did-not-see.md) (a save never destroys an unseen version),
  [ADR 0842](0842-platform-targets.md) (ports)

## Context

Two .NET calls that Folio's saves rest on promise less on macOS than on Windows (.NET 10, measured on APFS):

- `File.Move(overwrite: false)` looks first and renames afterwards. Two moves to one name both succeeded in 1998 of 2000 rounds, and one file was lost.
- `File.Replace` with a backup links the backup, then renames. Permissions, extended attributes (Finder tags) and the creation date were lost, and a
  version renamed over the file between the two steps was gone without a trace, which ADR 0853 forbids.

`FileLinks` also answered "one link" for every file, so a hard-linked file was replaced and its other name kept the old text.

## Decision

`MacFileSystem` (Core, internal) calls the system directly; the Windows code path is unchanged.

- **A move that must not replace** goes through `ExclusiveMove`: `renamex_np(RENAME_EXCL)`. A volume without it (ExFAT, FAT) has the name taken first with an
  empty file or folder, whose creation does fail when the name exists, and is then renamed over.
- **The replace of a document** copies permissions, ACL, extended attributes, flags and creation time to the temp file (`copyfile`, `setattrlist`), then
  swaps the two files in one step (`renamex_np(RENAME_SWAP)`). What the swap displaced is exactly what was there, and is examined as in ADR 0853.
- **When that is not possible** the in-place write of ADR 0031 runs: a volume that cannot swap (HFS+, ExFAT, FAT), an owner or permission that cannot be kept,
  a file that may not be deleted. A locked file is refused.
- **Other stores and exports** (`AtomicFile`) carry the metadata over too, then rename as before.
- **Temp and backup files** are created with at most the permissions of the document.
- **Hard links and file identity** come from `getattrlist`.
- `OperatingSystem.IsMacCatalyst()` counts as macOS: `IsMacOS()` is false in a Catalyst app (ADR 0850).

## Consequences

- If another program replaces the file while its metadata is copied, the copy is retried with the new file; if it still fails, the in-place path decides.
- On HFS+, ExFAT and FAT a save is not atomic, and the small gap of the in-place path (ADR 0853) applies.
- On ExFAT and FAT a new name is an empty file for a moment.
- Checked on APFS by the tests (`MacFileSystemTests`), and by hand with a small program on ExFAT, FAT32 and HFS+ disk images. **Not checked:** network shares, a file owned by
  another user, a sandboxed app, Intel Macs, and the Catalyst build itself.

## Platforms

- **Logic:** Core. ViewModels use `ExclusiveMove` for resetting the settings file.
- **Platform services:** static calls behind an OS check, like `FileLinks`; no new interface.
- **macOS:** this decision.
- **iOS companion:** desktop only (it does not write documents).
- **Data and protocol:** none.
- **Web layer:** not affected.
- **Linux (later):** keeps .NET's behaviour and its gaps; `renameat2` has `RENAME_NOREPLACE` and `RENAME_EXCHANGE`.

## Alternatives considered

- **`link()` then `unlink()` for the exclusive move:** two steps, needs hard links (not on ExFAT and FAT), and does not work for folders.
- **Always write in place on macOS:** keeps metadata, but a crash in the middle damages the file.

## References

- `man 2 rename`, `man 3 copyfile`, `man 2 getattrlist`, `man 2 access` (macOS 27)
