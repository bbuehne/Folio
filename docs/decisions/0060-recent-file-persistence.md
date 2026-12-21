# 0060. recent.json: coalesced atomic writes, corrupt file replaced on next write, last writer wins

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

`recent.json` lives in `%LOCALAPPDATA%\Folio\State` (ADR 0026). All Folio windows share one process, so
in-process concurrency is the real case; a second process only appears with a different or shared data
directory. Opening a file must never fail or stall because the recent list cannot be saved. Agents and
other tools can touch files in the state folder, so the same sharing rules as `settings.json` apply (ADR 0051).

## Decision

- Format: UTF-8 without BOM, indented JSON `{ "schemaVersion": 1, "files": [...], "folders": [...] }`;
  each entry is `{ "path", "lastOpened" (ISO 8601), "pinned" }`, in recency order.
- Atomic write: temp file `recent.json.<guid>.tmp` in the same folder, flushed to disk, then `File.Replace`
  (or `File.Move` when no file exists, retrying once as the other if another process raced us). The temp file is
  always deleted. The file is read with `FileShare.ReadWrite | FileShare.Delete`; no handle is kept.
  Both the write and the read are the shared `Folio.Core.IO.AtomicFile` / `SharedFile` helpers (also used by settings
  and documents); last-writer-wins and the `.corrupt` backup stay in this store.
- Mutations change memory immediately and queue one coalesced thread-pool write; `Flush()` writes synchronously
  and `Dispose()` flushes. The UI thread never waits on disk. A failed write (sharing, permissions, disk) sets a
  `WriteFailed` diagnostic, keeps the in-memory list, and is retried by the next change or `Flush()`.
- Load is tolerant: a missing file is empty with no diagnostic and nothing is created until the first change.
  Invalid JSON, empty or non-object content is `CorruptFile`: the list starts empty and the file is left untouched.
  Individual bad entries (missing, relative or non-string path) are skipped with `InvalidEntry` and duplicates
  collapse. A newer `schemaVersion` is read best-effort with `NewerSchema` (unknown fields are lost on the next
  write; stamped with the current version). An unreadable file (locked) is `UnreadableFile` and is not treated as corrupt.
- Corrupt file policy: it is replaced by the next successful write, after copying it to `recent.json.corrupt`
  (overwriting an older copy). The list is rebuilt data, so a one-deep backup is enough and an unusable file never
  blocks recording recents, unlike settings which hold user intent (ADR 0051).
- Multi-process: no locking or merging. Each process writes its own in-memory view atomically, so the file is
  never partial or corrupt, but the last writer wins and the other process's entries are lost until it writes again.

## Consequences

- A crash within the coalescing window can lose the last few opens; acceptable for a convenience list, and
  the shell should call `Flush()` on shutdown (Dispose does).
- Two processes with the same data directory can overwrite each other's additions. Single-instance (ADR 0027)
  makes this unusual; a merge-on-write (re-read, union, write) would close it if it ever matters.
- The shell (folio-72m.5 or later) should surface `Diagnostics` only if it wants to; losing the recent list is not an error dialog.

## Alternatives considered

- **Synchronous write on every Add:** stalls the UI thread on slow or antivirus-scanned disks.
- **Never overwrite a corrupt file (like settings):** the list would stay empty and unsaved forever for a file
  the user never edits by hand.
- **Cross-process mutex and merge:** more machinery than the single-instance design warrants.

## References

- ADR 0026, 0027, 0051; SPEC 5.1; ARCHITECTURE 8; Beads folio-72m.3
- File.Replace: https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace

## Addendum (2026-12-21, folio-yzu.2): a file that could not be read is never replaced by less

- **Decision.** A file another program holds when Folio starts is read again up to three times (about 0.15 s, `AtomicFile.RetryTransient`).
  If it still cannot be read, the list starts empty with `UnreadableFile`, as before, but the store remembers that it has not seen the
  file: before its first write it reads the file and merges it. While that read fails nothing is written (`WriteFailed`); the next
  change, or closing Folio, tries again. Before, the first change replaced a healthy file with the new entries only.
- **Merge.** What was opened since comes first, the file's entries follow in their order, an entry in both keeps a pin from either, and
  the limits apply. Something removed while the file was unreadable comes back if the file had it: the store cannot know. The merge
  raises `Changed`, usually on a thread-pool thread.
- This is not the general merge-on-write considered above: once the file has been read, the last writer still wins.
- The tab colors (`TabColorStore`, ADR 0823) do the same; for a path in both, the color set since wins.
- **Platforms:** Core only. macOS and Linux have no mandatory file sharing, so there it only covers permission and I/O errors.
