# 0080. Session and hot exit: content-addressed buffer files, buffers before session, cleanup last

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

SPEC 5.2 asks for session restore (windows, tabs, view modes, scroll) and hot exit (unsaved buffers survive close,
crash and restart, with a setting to turn it off). SPEC 5.3 requires that a restored buffer saves to exactly the bytes
the user would have saved before the restart. ADR 0026 and ARCHITECTURE 8 placed the data under
`%LOCALAPPDATA%\Folio\State\session.json` and `...\HotExit\` and sketched `<docId>.meta.json` + `<docId>.buf`.
Two facts shaped the design:

- `TextDocument` (ADR 0015) keeps line structure explicitly. A lone CR line ending followed by a line ending in LF is
  two lines in memory, but the characters read `\r\n`; re-parsing the text would merge them. Restoring "the text" is
  not enough to rebuild the same snapshot.
- Two files per buffer (meta + data) cannot be replaced atomically together, and a buffer that is rewritten in place
  can no longer match the session that referenced its previous content.

## Decision

- **Buffer file** (`HotExit\<sha256>.fhx`, one per dirty tab): magic `FolioHX1`, a UTF-8 JSON header (format version,
  tab id, encoding name, BOM, new-line ending, read-only reason, disk state with exact ticks, text length, payload kind
  and sizes), the decoded text (UTF-8, or raw UTF-16LE code units when the text holds a lone surrogate), then the
  offsets where the in-memory structure splits a CR from a following LF. Serialization is deterministic and the file is
  named by the SHA-256 of its bytes. It is written with `AtomicFile` and never rewritten in place; a file that already
  exists is re-hashed before it is reused.
- **session.json** (schema 1, UTF-8, indented): `savedAtUtc`, `hotExit`, `activeWindow`, and per window `placement`
  (ADR 0081), `activeTab` and ordered `tabs`. A tab has `id`, `path` or `untitledNumber`, `viewMode` (the shell's
  string), `viewState` (caret, first visible line, opaque string `blobs`), the last known `disk` state and a `buffer`
  reference (`file`, `sha256`, `length`). Load is tolerant: missing file is empty; unreadable, invalid JSON, non-object
  or over 16 MiB is a diagnostic and nothing is restored; a newer schema is read best-effort; malformed windows, tabs and
  fields are skipped with a diagnostic; unknown fields are ignored. Startup never throws.
- **Write order** (one writer at a time, on the thread pool): 1. every needed buffer file; 2. session.json via
  `AtomicFile`; 3. only after that succeeds, delete `.fhx` files (and their `.tmp` leftovers) the new session does not
  reference. A crash at any point leaves the previous session and all its buffers intact. Tests inject a failure at each
  step.
- **Scheduling:** `Update(snapshot)` stores the snapshot and arms a timer (1 s debounce, at most 5 s while updates keep
  coming); it never touches the disk. `FlushAsync` writes now; `ExitAsync` writes the final snapshot and stops updates;
  `Dispose` flushes. Unchanged documents (same immutable snapshot instance) are not re-encoded.
- **Restore** returns per tab `Clean(path)`, `DirtyRestored(buffer, originalDisk, diskChange)` with
  `Unchanged/Changed/Missing/Unknown/NotApplicable` (length, then SHA-256 of the current file), `Missing(path)` or
  `BufferUnavailable(path?, reason)`. Buffer names must be 64 lowercase hex + `.fhx` (no path traversal) and pass the
  length and hash checks. Buffers that exist at restore are not deleted until the shell calls `CompleteRestore()`.
- **Recovered buffers:** valid unreferenced buffers are returned when the session is unusable (all of them) or when they
  are newer than session.json by file-system time (a crash between steps 1 and 2). A tie is offered, because offering a
  stale copy is safer than hiding newer work.
- **Limits:** one buffer at most 256 MiB, all buffers of one session at most 1 GiB, a view-state blob at most 64 Ki
  characters and 8 blobs per tab. Over a buffer limit the tab is reported in `UnprotectedTabIds` with a diagnostic, and
  the shell must prompt for it on exit. A failed buffer write keeps the tab's previous buffer referenced, if any.

## Consequences

- No user file is ever written by this store; everything is under the two app-data roots.
- The shell must call `CompleteRestore()` after recreating restored tabs, and must treat `UnprotectedTabIds` from
  `ExitAsync` as tabs that still need the close prompt.
- A buffer is a full copy of the text: a 20 MB document costs about 22 MB on disk and one full encode and hash per
  write (measured 37 ms on the dev machine, 6 ms when unchanged, 52 ms to restore).
- Recovery by file time is best effort: if the clock or file times are changed by hand, a stale buffer may be offered.
- ARCHITECTURE 8 is updated: one `.fhx` file per buffer instead of `.meta.json` + `.buf`.

## Alternatives considered

- **`<docId>.meta.json` + `<docId>.buf` rewritten in place (ARCHITECTURE draft):** the pair is not atomic, and a crash
  between the buffer and the session leaves a session pointing at content it did not describe.
- **Store the original encoding's bytes:** the text may hold characters the encoding cannot represent until the user
  changes encoding; storing decoded text never fails and keeps the encoding as metadata.
- **Store all line starts:** exact but large; only split CR/LF positions differ from a re-parse.
- **Journal of edits:** smaller writes for huge files, much more code and recovery logic; revisit if large-file timing
  becomes a problem (M8).

## References

- SPEC 5.2, 5.3, 9.9; ARCHITECTURE 4.1, 7, 8; ADR 0015, 0026, 0031, 0034, 0051, 0060, 0063, 0081, 0082
- Beads: folio-72m.4
