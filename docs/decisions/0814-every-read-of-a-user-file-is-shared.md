# 0814. Every read of a user file is shared with writers and deleters (amends ADR 0813)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-kmr (M8, discovered from folio-64r); amends ADR 0813 (document-folder images read into memory) and ADR 0375
  (what a read lets other programs do). ADR 0813 itself is on `main` (folio-64r) and not in the branch this was written on, so the
  amendment is a separate record; fold it into 0813 at merge if wanted.

## Context

ADR 0813 made the preview's image path read through `SharedFile` (`FileShare.ReadWrite | Delete`, closed before returning).
Two other readers of the same images still used `File.ReadAllBytesAsync`, which opens with `FileShare.Read`: HTML export
(`HtmlExportImages.ReadAsync`) and Copy as Rich Text (`RichClipboard.ReadPictureAsync`). While they read, an agent's write
or delete of the image is refused (SPEC 5.3/9.9, ADR 0031). A fix per call site does not stop the next `File.ReadAllText`.

## Decision

- Both readers use `SharedFile.ReadUpToAsync`. Export reads up to `DocumentFolderFiles.MaxFileBytes + 1` and refuses a longer
  file with the existing "image size limit" problem; rich copy reads up to `budget + 1` with its existing check. Error
  behaviour is unchanged (`IOException` / `UnauthorizedAccessException` become the same per-image problem text).
- `RunMarker` (Folio's own app data) also reads through `SharedFile.ReadAllBytes`, so no convenience reader remains in `src/`.
- Rule, enforced by `tests/Folio.Architecture.Tests/SharedReadRulesTests`: no `File.ReadAll*` / `ReadLines` / `OpenRead` /
  `OpenText` anywhere in `src/`; no `FileShare.Read` / `FileShare.None`, and no `new FileStream` / `File.Open` /
  `File.OpenHandle` without a sharing argument, except in four listed files that only write Folio's own data or a new file
  (AtomicFile, RollingFileLoggerProvider, WorkspaceFileOperations create-new, Folio.Setup Payload). The check blanks comments
  but is textual: a `//` inside a string literal hides the rest of its line, and a sharing mode held in a variable passes if
  its name contains "Sharing".

## Consequences

- A write or delete of a document image is never refused by an export or a rich copy. A *rename over* the file is still
  refused by Windows while any handle is open, even one opened with `FileShare.Delete` (see `AgentWrites`, folio-53e); the
  reads now hold the handle only for the read itself.
- A file that is deleted while read stays "delete pending" until the read ends, and a new file of that name is refused until
  then (Windows semantics); the tests wait for that step only.
