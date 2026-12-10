# 0520. Workspace tree: what it lists, how it filters, and how it follows the active tab

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

SPEC 5.7 asks for Open Folder with a sidebar tree, a filter for supported types and a hidden-files toggle, and says the
tree respects `.gitignore`. It does not say whether ignored entries are hidden or shown, what "hidden" means on Windows,
or how the tree relates to the open tabs. Folio's first job is watching files that agents rewrite, which often happens in
gitignored output folders.

## Decision

- **Lister in Core.** `Folio.Core.Workspace.WorkspaceTreeLister` lists one folder at a time (lazy; a folder is listed
  when it is expanded). Folders come first, then files, each in ordinal case-insensitive name order. It reuses
  `WorkspaceFileEnumerator`'s ignore machinery (`LoadAncestorRules`, `IgnoreRules`, `GitIgnoreFile`,
  `WorkspaceDefaults.ExcludedDirectoryNames`); there is no second matcher (ADR 0500). It reads no file except ignore files.
- **Hidden** = the Hidden or System attribute, or a name starting with `.`. Hidden entries are left out by default;
  View > Show Hidden Files shows them dimmed.
- **Ignored** = matched by the ignore rules, inside an ignored folder, or one of the always-skipped folder names
  (`node_modules`, `.git`, `bin`, `obj`). Ignored entries are **shown dimmed by default** (an agent's output in `build/`
  must stay reachable); View > Show Ignored Files off leaves them out.
- **Show Only Supported Files** (default off) keeps files whose extension Folio knows (`FormatInfo.IsKnownExtension`);
  folders always stay so the user can walk into them.
- **One folder per window.** `WindowViewModel.WorkspaceRoot` is the window's current workspace root (absolute, no
  trailing separator, null when none); Quick Open (folio-y2u.3) and Find in Files (folio-y2u.6) search under it.
- **The tree follows the tab in front:** when the active tab's file is under the root, its folders are expanded and it is
  selected.

## Alternatives considered

- Hiding ignored entries by default (VS Code's `files.exclude` style): hides exactly the generated files Folio exists to
  watch.
- Eager full listing: slow and unbounded on large repositories; lazy listing keeps a large `node_modules` out.

## References

- SPEC 5.7; ADR 0500; Beads folio-y2u.1
