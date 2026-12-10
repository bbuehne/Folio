# 0522. Delete moves to the Recycle Bin only, through IFileOperation

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

The tree's Delete must never destroy data. `Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile` with `RecycleOption`
and `SHFileOperation` with `FOF_ALLOWUNDO` both fall back to a **permanent** delete without telling the caller when the
item cannot be recycled (a drive without a Recycle Bin, an item larger than the bin, some network shares).

## Decision

- `Folio.Core.Workspace.ShellRecycleBin` (Windows only) uses the shell's `IFileOperation` on a dedicated STA thread with
  `FOF_ALLOWUNDO | FOFX_RECYCLEONDELETE | FOFX_EARLYFAILURE` and no UI.
- A progress sink's `PreDeleteItem` returns `E_ABORT` unless the shell reports `TSF_DELETE_RECYCLE_IF_POSSIBLE`, so an item
  that would be deleted permanently is not deleted; the user sees "nothing was deleted". After the operation the path
  must be gone, else it is reported as a failure.
- The view model asks first. The confirmation says the item goes to the Recycle Bin and names open tabs, and tabs with
  unsaved changes, that the item affects. No new dependency.

## Verification

- `ShellRecycleBinTests` recycles a real temporary file and folder, finds them in `$Recycle.Bin` with their content,
  and then deletes only the items it created.
- **Not verified:** the refusal path (a drive with no Recycle Bin, or an item too large for it). Neither can be produced
  in a unit test on this machine. The guard is written against the documented `TSF_DELETE_RECYCLE_IF_POSSIBLE` flag
  (0x80), checked in the current Win32 docs.

## References

- SPEC 5.7; Beads folio-y2u.1
