# 0508. The folders Find in Files skips stay a constant for now (no settings key)

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-y2u.6

## Context

folio-y2u.6 asked whether `ExcludedDirectoryNames` (`node_modules`, `.git`, `bin`, `obj`; `WorkspaceDefaults`, ADR 0501)
should become a setting. `SettingsSchema` has no list-valued setting type yet, and the settings file is a shared contract.

## Decision

- Not in this task. The panel passes `ExcludedDirectoryNames = null` (the defaults) and `UseIgnoreFiles = true`. The
  "Files to exclude" box covers per-search needs (`**/dist/**`).
- Follow-up folio-y2u.12: a string-list setting type and a key shared with Quick Open and the tree. The engine already takes
  the list in the query, so the change is additive.

## Consequences

- A user who wants `bin` searched cannot do so yet (the include box does not override a skipped folder).

## References

- SPEC 5.7; ADR 0500, 0501; Beads folio-y2u.6, folio-y2u.12
