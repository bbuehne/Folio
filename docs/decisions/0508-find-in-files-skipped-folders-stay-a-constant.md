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

## Addendum (folio-y2u.12, 2026-12-20): now a setting

- **Status of this addendum:** Accepted (revisit). The "constant for now" decision above is superseded for search and Quick Open.
- Key `search.excludedFolders`, a `StringListSetting` (the list kind added for `history.exclude`, folio-a0n.4), default
  `node_modules`, `.git`, `bin`, `obj` (the content of `WorkspaceDefaults.ExcludedDirectoryNames`, which stays as the default
  and the fallback for hosts without settings). Entries are one folder name each, trimmed, matched exactly and without case at any
  depth; validation `WorkspaceDefaults.ValidateFolderName`: not empty, at most 255 characters, no `\` or `/`, none of
  `: * ? " < > |` or a control character, no leading or trailing space, no trailing dot. At most 100 entries, repeats without case
  dropped. An empty list is valid (search everywhere) and is not the default, so it is written to the file. An invalid file value
  is ignored with a diagnostic and the default stays (as `history.exclude`).
- Naming: group `search` (a new settings group, `SearchSettings` on `FolioSettings.Search`), property `ExcludedFolders`; camelCase
  as the other keys.
- **When a change takes effect.** Find in Files reads the setting when a search starts (`FindInFilesViewModel.SearchNow`), so it
  applies to the next search; a search already running keeps the names it started with. Quick Open's `WorkspaceFileIndex` gets
  the names when the workspace creates it, and `AppViewModel.ExcludedFoldersChanged` makes each workspace call
  `WorkspaceFileIndex.SetExcludedDirectoryNames`, which schedules a rebuild like any invalidation: the list follows after the
  index's refresh delay (400 ms) plus the build; the old list serves until then.
- **Not changed, on purpose.** The workspace watch (`WorkspaceViewModel.IsWatchExcluded`), the Activity feed filter and the folder
  tree's "ignored" marking keep using the constant: they decide what is watched and shown dimmed (ADR 0523, a cost and safety
  rule for huge busy folders), not what a search covers. Removing `node_modules` from the setting therefore makes it searchable,
  but changes inside it are still not watched. Revisit if users want the tree to follow.
- UI: Settings > Files > Search, one card with the same add / edit-on-focus-loss / remove list as "Your own excluded names". The
  list logic is the new reusable `StringListEditorViewModel`; the history list still has its own older copy of that logic
  (migration is a follow-up). Reset to default is the card's own Reset button (`ResetToDefault`). Searchable in Settings search
  (keywords: find in files, quick open, skip, node_modules, folder).
- **Platforms:** the setting is OS-neutral data (a list of folder names, no paths), read through `FolioSettings`. Case-insensitive
  matching follows Windows; a macOS port compares the same names (case sensitivity of that file system is a port decision).

## References

- SPEC 5.7; ADR 0500, 0501, 0523, 0833; Beads folio-y2u.6, folio-y2u.12
