# 0031. Save replace strategy: temp file + File.Replace with backup, in-place fallback

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09 (Proposed in M0; decided in folio-72m.1)

## Context

Saving must survive a crash mid-write and keep the file exactly as the user
left it apart from their edits (SPEC 5.3), and must not fight with agents
that rewrite the same files (SPEC 5.4). The agent simulator (folio-53h.8)
found that on Windows a handle opened without `FileShare.Delete` makes
temp-rename and delete/create saves fail, so Folio must never hold one.

`ReplaceFileW` (behind `File.Replace`) opens the replaced file with
`GENERIC_READ | DELETE` and share mode read/write/delete, needs write access
to it, and keeps creation time, short name, object id, DACLs, security
attributes, encryption, compression and named streams. The resulting file has
the **file ID of the replacement**, so a hard link to the old file keeps the
old content. With no backup name, error 1176 can leave the target deleted;
with a backup name the original is always either in place or at the backup
name (errors 1175/1176/1177).

## Decision

`DocumentFile.WriteAsync` (`AtomicWriter`, built on the shared `Folio.Core.IO.AtomicFile` temp-write and `SharedFile` read helpers), in order:

1. **Symlink:** follow to the final target and write that; the link stays a link.
2. **Target missing:** write a temp file beside it, flush to disk, rename with no overwrite.
3. **Read-only attribute:** refuse (`TargetReadOnly`); never clear it ourselves.
4. **More than one hard link** (`GetFileInformationByHandle.nNumberOfLinks`): write in place.
5. **Otherwise:** temp file `.~<name>.<random>.folio-tmp` in the same folder,
   `Flush(true)`, then `File.Replace(temp, target, backup, ignoreMetadataErrors: false)`,
   then delete the backup. On failure: if the target is missing, move the
   backup back; delete the temp; fall back to in-place.
6. **In place:** open with `ReadWrite | Delete` sharing, read the original,
   write a flushed backup copy beside it, overwrite + `SetLength` + `Flush(true)`.
   If that fails, write the original back from memory; only if that also fails
   is the backup kept and reported (`OriginalInBackup`, with its path).

Reads use `FileShare.ReadWrite | FileShare.Delete` and close the handle before
returning. Encoding is split from writing (`DocumentCodec.Encode` returns the
SHA-256 first) so M3 can arm the self-save suppressor before any byte is
written. Cancellation is honoured until the replace or in-place write starts.

## Consequences

Verified by tests in `tests/Folio.Core.Tests/Documents/DocumentFileTests.cs`
on local NTFS (Windows 11): creation time, Hidden attribute and an explicit
ACE survive the replace; a read-only file fails cleanly with bytes intact; a
second handle with `FileShare.ReadWrite` (no Delete) makes `File.Replace` fail
and the in-place fallback succeeds (that handle then reads the new bytes); a
handle with only `FileShare.Read` makes the save fail with
`SharingViolation` and the original intact; a hard-linked file is written in
place so both names see the new content; saving through a symlink writes the
target; no temp or backup files remain after success or failure.

Not verified: network (SMB) and WSL (`\\wsl$`) paths, ReFS, and the
recovery branch after `ERROR_UNABLE_TO_MOVE_REPLACEMENT_2` (cannot be
provoked in a test). On a share without `ReplaceFile` support the in-place
fallback is expected to run. If the folder is not writable (no temp/backup
possible) the save fails cleanly even if the file itself is writable.
Temp/backup files appear briefly beside the target; the M3 watcher must
ignore `.~*.folio-tmp` and `.~*.folio-bak`.

## Alternatives considered

- **Always in place:** keeps identity and links, but a crash mid-write damages the file.
- **`File.Replace` without a backup name:** error 1176 can leave the target deleted.
- **`ignoreMetadataErrors: true`:** would silently drop a restrictive ACL on
  some shares; the in-place fallback keeps it instead.
- **Rename-over (`File.Move` with overwrite):** loses creation time, ACLs and streams.

## References

- SPEC 5.3, 5.4, 9.9; ARCHITECTURE 4.3; ADR 0014, 0015, 0016, 0034
- Beads: folio-72m.1 (notes from folio-53h.8)
- ReplaceFileW: https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-replacefilew
- File.Replace: https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace
- GetFileInformationByHandle: https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfileinformationbyhandle

## Amendment 2026-12-10 (folio-53e)

`FileShare.Delete` on Folio's reads lets other programs delete the file or rename it away, but not rename another file
over it: on Windows that fails with "access denied" while Folio's read is in progress, whatever the sharing mode. Reads
therefore hold the file only for the read itself and the change monitor reads rarely; measured and documented in ADR 0375.
