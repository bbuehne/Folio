# 0341. Self-save suppression: registration before the write, no time window after it

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.2

## Context

SPEC 5.4: "Suppress events caused by the app's own saves (compare against the hash we just wrote)." Watcher
notifications are late, duplicated and reordered; an in-place write (hard links, or after `File.Replace` fails, ADR 0031)
can be observed half written; and an agent may write the file a moment after Folio did, which must be reported. A
suppression window ("ignore changes for N seconds after a save") would hide exactly that last case.

## Decision

`ISelfSaveRegistry` (implemented by `FileChangeMonitor`) and `SelfSaveRegistration`:

1. **Before the first byte**, the save path calls `Register(path, sha256)` with `EncodedDocument.Sha256`. The entry is
   recorded synchronously, under a lock, on the caller's thread. `DocumentFile.WriteAsync/SaveAsync/SaveAsAsync` have
   overloads taking an `ISelfSaveRegistry`; they register inside the write task, call `MarkWritten()` after
   `AtomicWriter.Write` returns, and dispose the registration in every case (disposed without `MarkWritten` = failed).
   The bytes and the strategy are unchanged (tested byte for byte against the overload without a registry).
2. **While a registration exists** (in flight, or completed but not yet processed by the monitor loop), a probe of that path:
   - that sees the registered hash: drops it, takes it as known content, and consumes that registration and older ones;
   - that sees anything else: holds (reports nothing). A missing file is held the same way.
3. **Completion** is queued to the monitor loop, which removes the registration. A written save sets the known hash to the
   written hash; then the path is re-probed in both cases. The re-probe reports any content that is not the known hash:
   an agent's write that landed after (or raced) our save is reported with `PreviousSha256` = our hash, and a failed
   save that nevertheless changed the file (partial in-place write, or bytes that landed before an exception) is
   reported rather than silently accepted, because the document still believes the old content is on disk.
4. **Expiry.** There is no window after a save: once the written hash is the known hash, later or duplicate
   notifications of our save find unchanged content and are ignored by the ordinary hash comparison, however late they
   come, and an external write is always reported. The only timeout is for a registration that is never completed or
   disposed (a caller bug): after `SelfSaveInFlightTimeout` (2 minutes) it is treated as failed and the path re-probed.
   A `MarkWritten` after that is ignored.
5. Paths are keyed case-insensitively after `Path.GetFullPath`. The registration uses the path the document is watched
   under; for a symlink, `AtomicWriter` writes the final target and the monitor reads through the link.

## Consequences

- A genuine external write is suppressed only if its bytes are exactly the bytes Folio wrote, which is "no change".
- An external write that lands while our save is in flight is reported only after the save finishes (normally
  milliseconds; at most the in-flight timeout).
- The ViewModels do not pass a registry yet: `DocumentTabViewModel` calls `DocumentFile.SaveAsync(snapshot, ct)`. Wiring
  the app's monitor into the tab save path belongs with the state machine and tab integration (folio-e33.3 / e33.5).
