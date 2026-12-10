# 0541. Quick Open file index: one per workspace, built off the UI thread, rebuilt after changes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10

## Context

Quick Open searches the files of the window's workspace folder. The list must follow .gitignore and the skipped folders
exactly as the tree and Find in Files do (ADR 0500, 0501), stay responsive on 20,000 files, and follow files that agents
add, remove and rename.

## Decision

- `Folio.Core.Workspace.WorkspaceFileIndex` lists the root with `WorkspaceFileEnumerator` (no second ignore matcher) on a
  thread-pool thread. `Start()` returns at once. The result is an immutable snapshot (`Files`); readers never see a
  half-built list. The first build also publishes a partial snapshot every 5,000 files so results appear early; a
  rebuild publishes only when complete, so the old list serves until the new one is ready.
- `WorkspaceViewModel.FileIndex` creates the index on first use and owns it (disposed with the workspace). It is kept
  current by the same folder events the tree consumes (`WorkspaceViewModel.OnFolderChange`, ADR 0523) and by the
  workspace's own file operations (`Changed`). Each Ctrl+P makes a new `QuickOpenViewModel` over the same index, so the
  second Ctrl+P does not list the disk again.
- `Invalidate` is debounced: a rebuild starts 400 ms after the last change, at most 3 s after the first change of a burst,
  and cancels a build in progress. A content change to a file (`FolderEntryChangeKind.Changed`) and the deletion of a file
  that was never in the list do not rebuild. A change to `.gitignore` or `.git/info/exclude` does.
- Searching runs on the thread pool; the newest query wins and older ones are cancelled. At most 100 rows are shown, with
  the total in the status line.

## Measured

Core test `A_20000_file_workspace_builds_in_the_background_and_ranks_each_query_quickly`. One run, warm file cache, Debug
build, real temp folder: 20,000 source files in 100 folders, plus 5,000 files each in `node_modules` and a gitignored
folder (neither was listed). `Start()` returned in 0 ms and the build finished in 48 ms. Ranking all 20,000 paths took
26 ms for `w`, 52 ms for `wid`, 10 ms for `m042wid120`, 101 ms for `src/m0/w`, 9 ms for a query that matches nothing and
106 ms for `WidgetView`. The test bounds are loose (1 s per rank, 20 s build). A cold disk was not measured.

## Consequences and limits

- A rebuild lists the whole workspace again (there is no incremental update): a build tool writing files into a folder
  that is neither gitignored nor one of the skipped folders causes one rebuild per quiet period. The cost is the build
  time above. Incremental updates need the ignore rules per changed path: follow-up if it hurts.
- Changes inside the skipped folders are not watched (ADR 0523), which matches the list.
- Ranking is a full scan per keystroke (about 100 ms worst case in Debug for 20,000 matches). If it hurts, narrow the
  previous result when a query only gets longer.

## References

- ADR 0500, 0501, 0523, 0540; SPEC 5.7; Beads folio-y2u.3
