# 0180. The Windows read-only attribute is file state, shown from the first paint

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

A file with the read-only attribute opened editable and the save failed later (`TargetReadOnly`, ADR 0031). ADR 0016's
`ReadOnlyReason` is about the text (it would not round-trip), is stored in the `TextDocument` and in hot-exit buffers.
The attribute is about the file, can change at any time, and does not make the text unsafe to copy elsewhere.

## Decision

- `DocumentTabViewModel` has a separate `IsReadOnlyFile`. `IsReadOnly` is true for either cause; `ReadOnlyReason` still
  reports only the text. `ReadOnlyMessage` explains the attribute and offers Save As. `TextDocument` and the buffer
  format are unchanged.
- The attribute is read before the tab is added (`WindowViewModel.LoadIntoNewTabAsync`), so the editor opens read-only.
- Save and autosave are blocked; **Save As stays available** (a copy of the text is the way out). Content read-only
  still blocks Save As (ADR 0016).
- It is re-read off the UI thread (one stat) by `RefreshFileAttributesAsync` when the tab becomes active, after revert,
  and cleared after any successful save. A change while the tab is open sends `doc.setOptions {readOnly}` to the page
  (`BridgeSession`). There is no change monitor yet (M3); it can call the same method for an attribute-only event.
- A failed save does not flip the tab to read-only: the dirty buffer must stay editable and saveable elsewhere.

## Consequences

- A tab with unsaved edits whose file becomes read-only locks the editor until the attribute is cleared; Save As keeps the text safe.
- Tests copy to a temp dir before setting attributes.

## Later

- 2026-12-29 (folio-kgc.56): the file is also looked at again when its window comes to the front, so a change made in File Explorer or
  Finder is noticed on return. Coming to the front never starts a second read of the same file beside one under way; one more follows it.
- On a Mac "Locked" in Finder counts too (`FileProtection.Locked`). It is a file flag that neither the permissions nor .NET's
  attributes show, so before this only the save failed. Folio reads the flag and never clears it.

## References

- ADR 0016, 0031; Beads folio-72m.21
