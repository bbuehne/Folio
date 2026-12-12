# 0809. Read-only files in Save All, close and exit: one message with Save As, Skip or Cancel

- **Status:** Accepted (revisit)
- **Date:** 2026-12-12
- **Task:** folio-6ef (M8); builds on ADR 0180 (read-only attribute is file state) and ADR 0016

## Context

`DocumentTabViewModel.SaveAsync` returns false at its first line for a read-only tab (ADR 0180) and shows nothing. Save All,
the Save answer of the unsaved-changes prompt (close tab, close window, exit via `CloseGuard`) stopped at that tab and
returned false, so the user saw nothing happen and later tabs were not saved. No text was lost (the buffer stays dirty), but
the failure was silent.

## Decision

- One helper, `SaveBatch.SaveAsync`, does the saving for Save All and for `CloseGuard`'s Save (so close tab, close
  window and both exit flows behave the same). It saves the writable dirty tabs in order; a real failure or a cancelled
  Save As for an untitled tab still stops the batch as before.
- Tabs whose file is read-only are collected, not treated as failures. After the writable ones are done, **one**
  `PickChoiceAsync` message names the files (full path) and offers:
  - **Save As...**: Save As for each blocked tab in turn (a copy; the original is never written). A cancelled or failed Save As
    returns false and the tab stays dirty.
  - **Skip**: only in Save All. Skipped tabs stay dirty; Save All returns false ("not everything was saved").
  - **Cancel** (dismissing the dialog): the same as Skip for the result; nothing more is done.
- Closing and exiting offer only Save As and Cancel: Skip would have to either close and lose the text or not close, and
  "Cancel" already means the second. Close and exit therefore never proceed while unsaved text of a read-only file would be
  lost. "Don't save" is unchanged and shows no read-only message (the user chose to discard).
- A tab that turns read-only during the batch (`SaveAsync` false and `IsReadOnly` now true) is handled the same way.
- Single-tab Save is unchanged: the command is disabled for a read-only tab (`CanSave`) and the banner and `ReadOnlyMessage`
  already explain why and offer Save As (ADR 0180). `SaveAsync` itself still returns false silently when called directly;
  the callers that batch it now explain.
- A tab that is read-only because of its content (`ReadOnlyReason`, ADR 0016) cannot be dirty or Save As'd; if one ever
  reached the batch, Save As returns false and it counts as cancelled.

## Consequences

- No more silent no-ops; the file(s) are named so the user can clear the attribute (and Save All again) or save a copy.
- Revisit: a "Save As" for several files asks for each path in sequence; a combined "copy all to a folder" is not built.

## References

- ADR 0016, 0180; Beads folio-6ef (discovered from folio-hks)
