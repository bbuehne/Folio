# 0835. Activity feed and follow mode: what changed in the open folder, and following the file being written

- **Status:** Proposed (owner decisions q44 and q45 pending; the rest is the orchestrator's)
- **Date:** 2026-12-17
- **Tasks:** folio-d64.3 (epic folio-d64)
- **Builds on:** [ADR 0523](0523-workspace-folder-watch-routing.md) (folder watch per workspace), [ADR 0500](0500-workspace-enumeration-and-gitignore-semantics.md)
  (ignore rules), [ADR 0833](0833-local-history.md) (local history of open tabs), [ADR 0834](0834-change-highlights.md) (change marks),
  the no-activate rules of the shell (a Folio window never takes focus from another app on its own)

## Context

With a folder open, an agent often writes several files in a row. Today Folio shows a change only in a tab that is open,
and the workspace tree re-lists silently. "Which files did the agent just touch, and in what order?" and "show me the file
it is writing now" have no answer.

What exists:

- The workspace's folder watch (`FileChangeMonitor.WatchFolder`, ADR 0523) reports `FolderEntryChange` events (created,
  changed — size or time —, deleted, renamed) for every entry under the open folder, without reading any file. The
  always-skipped folders (`node_modules`, `.git`, `bin`, `obj`) are not watched; the gitignore matcher (ADR 0500) is available.
- Open tabs have local history (ADR 0833): every outside write of an open file is a stored version, so a diff of "before
  and after this write" exists for open files without new reads.

## Decision

### Decided (orchestrator)

- **The feed** is a panel of the window that has a folder open (View > Activity, command palette; F6 region; Fluent
  theme; keyboard and screen-reader complete). One row per file, newest activity first: file name and folder (relative to
  the workspace root), what happened last (Created, Changed, Deleted, Renamed from …), how many changes in this session,
  when (relative, absolute in the tooltip), and whether it is open in a tab.
- **Source:** the workspace's existing folder watch plus the open tabs' file events. **No file is read for the feed** (no
  new handles on files agents write); size, when shown, comes from the folder entry's metadata.
- **Filtering:** files the tree hides (always-skipped folders, gitignored files when the tree hides them) are not listed;
  folders themselves are not listed, only files. A toolbar filter box narrows by name.
- **Coalescing:** a burst of writes to one file updates its row (count, time) instead of adding rows; the list re-sorts at
  most every 250 ms. The feed holds at most 1,000 files (oldest activity dropped) and lasts for the session: closing the
  folder or Folio clears it (local history is the durable record).
- **Actions per row:** Open (or go to its tab); for open files, **Show changes**: a read-only diff of the version before
  the newest outside write against the current version, from local history (ADR 0833's version diff); for files that are
  not open the row offers Open only, and says that changes are diffable from the next write on.
- **Follow mode** is a toggle in the feed (and View menu), **off by default**, per window. While on, an outside write to a
  file under the folder makes Folio show that file in the window as decided in q45, then scrolls to the first change mark
  (ADR 0834). Guards: never activates the window or takes focus from another app (no-activate rules); at most one switch per
  2 s; no switch within 3 s of the user typing, scrolling or switching tabs in that window (the user's own navigation wins);
  a switch the guards held back is done when they allow, to the newest file. Turning follow off stops at once.
- **Announcements:** the feed's live region is quiet by default (screen readers are not told of every agent write);
  follow mode announces the file it switched to.

### For the owner (q44, q45)

1. **Feed scope** (q44): every file under the open folder (from the folder watch; no reads), or only files open in tabs.
2. **What follow mode does with a file that is not open** (q45): open it in a new tab and switch to it; switch only among
   files already open in tabs; or never switch, only move the file to the top of the feed with a "Go" highlight.

## Consequences

- Without a folder open, the feed shows only open tabs' activity (the folder watch does not exist).
- A write the folder watch coalesces (two writes within its debounce) is one change in the feed.
- Diffs exist only for files that were open when they changed; the row says so.
- Tests: feed coalescing, ordering, filtering and caps with a fake clock; follow-mode guards (rate, user-activity hold,
  no activation) in ViewModels; a FlaUI smoke (an outside process writes three files; the feed lists them in order;
  follow switches tabs without the window taking focus); screenshots.

## Alternatives considered

- **Reading changed files to show sizes and diffs for every file:** new handles on files agents are writing (what
  ADR 0375, 0832 avoid) and a second history outside ADR 0833's open-tabs scope. Rejected; open the file to get its history.
- **A persistent activity log across sessions:** overlaps local history; the session feed answers "what is happening now".
