# 0835. Activity feed and follow mode: what changed in the open folder, and following the file being written

- **Status:** Accepted (2026-12-17; owner decisions q44, q45, the rest the orchestrator's, revisit)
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

### Owner decisions (2026-12-17, q44, q45)

1. **Feed scope:** every file under the open folder (from the folder watch; no reads).
2. **Follow mode and a file that is not open:** open it in a new tab and switch to it (within the guards above). Opening it
   also starts its local history (ADR 0833), so its next change is diffable.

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

## Addendum 2026-12-17: the model (folio-d64.3.1, Accepted (revisit))

Built in `Folio.ViewModels/Activity` (no WPF); the panel, menu, palette, toggle and page wiring are folio-d64.3.2.

### API for the panel

- `WindowViewModel.ActivityFeed` (`ActivityFeedViewModel`, one per window, lives as long as the window): `Rows` (newest activity
  first, filtered), `FilterText`, `FileCount`, `IsEmpty`, `EmptyText`, `StatusText` (outcome of the last row action),
  `RefreshTimes()` (the panel calls it on a slow timer while shown; every re-order calls it too), `Follow`.
- `ActivityRowViewModel`: `Name`, `Folder` (relative, Windows separators; the full folder for a tab's file outside the folder),
  `RelativePath`, `FullPath`, `Kind`/`KindText` ("Renamed from docs\old.md"), `Count`/`CountText`, `LastTime`, `TimeText`,
  `AbsoluteTimeText` (tooltip), `Size`/`SizeText`, `IsOpenInTab`, `OpenText` ("Open" / "Go to tab"), `CanShowChanges`, `ChangesNote`
  (for unopened files: "Not open: open it to see its changes from the next write on."), `AccessibleName`, `OpenCommand`,
  `ShowChangesCommand`.
- Show changes: the newest `External` entry of the file's local history; the left side is its `PreviousHash` blob, else the next
  older version with content; the right side is the tab's current text ("Current" / "Current, not saved"). The tab is put in
  front, then `IEditorPageLink.OpenVersionDiffAsync` (the tab's `BridgeSession`) shows it. Messages go to `StatusText`.
- `FollowModeViewModel`: `IsOn` (off by default), `NoteUserActivity(FollowUserActivity)`, `Announcement` + `Announced`
  (polite live region), `Switched` (`FollowSwitchedEventArgs`: tab, path, `OpenedNewTab`, `GoToFirstChangeMark`), `HasPendingSwitch`.

### Sources (no double counting, no own saves)

The folder watch reports `FolderEntryChange` (now with `Length`, from the stat it already compares; no file is opened); the
change service raises `WatchedFileChanged` (a `FileChange` of a file an open tab watches, after the tab handled it). A file open
in a tab counts its tab's content changes and ignores the folder watch's "changed" (the tab's watch confirms content by hash and
never reports Folio's own saves); created, deleted and renamed come from the folder watch whenever it covers the path. A tab's file
outside the folder (or with no folder open) counts all of its tab's events, in the tab's window only. A folder created with files in
it is one folder event (ADR 0523): its files appear in the feed from their next change. A deleted folder marks the rows under it
deleted; a renamed folder moves them.

### Filtering

`WorkspaceTreeLister.IsShown` gives the tree's own answer for one path (hidden names on every segment, the supported-types filter,
ignore rules folder by folder as `List` applies them) and `WorkspaceViewModel.TreeHides` asks it with the tree's current options.
On top: always-skipped folders and Folio's scratch files are never listed. Limit: the Hidden/System attributes are not checked
(that needs a query of the entry). The first change in a folder whose rules are not cached yet reads its `.gitignore` files on the
UI thread (small reads, cached as for a listing). Toggling a tree filter or changing an ignore file drops rows the tree now hides;
rows of files it shows again come back with their next change.

### Follow mode: guards and the activity signals contract

- At most one switch per 2 s; none within 3 s of the user's activity in the window; a held-back switch is done when the guards
  allow, to the newest file written meanwhile; turning follow off drops a pending switch, and a file still loading for follow is
  opened but not switched to.
- Activity signals: the window reports itself (1) every change of its selected tab that follow did not make
  (`FollowUserActivity.TabSwitch`; this includes opens and closes by the user or by another program's `folio file.md`) and (2) every
  `Edited` change of one of its tabs (`Typing`). **The shell must report** scrolling of the editor and of the preview
  (`NoteUserActivity(FollowUserActivity.Scrolling)`) and may report typing it sees before the edit arrives. Wiring point for
  folio-d64.3.2: the page's scroll (wheel, keys, scrollbar) in either pane, and the isolated HTML view's scroll.
- Never activates or focuses: an open tab is selected with `ActiveTab` only (`IActivityFeedHost.SelectTabForFollow`); an
  unopened file goes through the window's open path in a quiet form (`WindowViewModel.OpenQuietlyAsync`: no window brought
  forward, the new tab added unselected, no error dialog for a binary, too large or missing file, not added to the recent files),
  then selected the same way. Tested against `IWindowManager.ActivateWindow` and `RegionFocusRequested`.
- Decided here: a file open in **another** window is not switched to (that window's selection belongs to its user); a file that
  is not open is opened only when Folio knows its format (`FormatInfo.IsKnownExtension`), so images and build output never open
  tabs; deletions never trigger follow. Follow mode stays on across a folder change; a pending switch is dropped.
- Go to the first change mark: no host-to-page message for it exists on main (ADR 0834 has `clearChangeMarks` only). The model
  raises `Switched` with `GoToFirstChangeMark` (false for a tab follow just opened: it has no marks). Wiring point for
  folio-d64.3.2: add an `editor.action` value (for example `goToFirstChangeMark`, through `protocol.ts` and the generator) that the
  page runs once the document is shown, raised from `Switched`.
- Announcements: "Following: switched to a.md" / "Following: opened a.md"; nothing else is announced by the model.

## Addendum 2026-12-17: the panel, shortcut, scroll signal and first-change action (folio-d64.3.2, folio-d64.3.3, Accepted (revisit))

### The panel

`Controls/ActivityPanel` (a UserControl over `ActivityFeedViewModel`) sits in its own column of the window right of the document area
(320 px, no splitter yet), shown while `WindowViewModel.IsActivityPanelOpen`. Rows are a `ListBox` of `ActivityRowViewModel`; Enter opens,
**Ctrl+Enter shows the changes** (the key chosen for Show changes; the same actions are buttons on the row for the mouse and UI Automation, with
`IsTabStop` off so Tab walks the list once, not two buttons per file), double-click opens, Down in the filter goes to the list, Escape
clears the filter and then closes the panel. Row names are `AccessibleName`; the unopened-file note is the row's help text and a visible line.
Relative times are recomputed every 15 s by a `DispatcherTimer` that runs only while the panel is visible (and once when it opens). The
panel is `FocusRegion.Activity`, last in the F6 order (after History), and View, Activity gives its list the keyboard (the filter box when
there is no row). Closing it with the keyboard inside returns the keyboard to the tab strip.

### Commands and the shortcut

- `view.activity` "Activity", View menu `_Activity` (checked while open), **Ctrl+Shift+A**. Checked against the command registry (a test
  asserts exactly one command has it, scoped gestures included), Monaco's defaults (none; its block comment is Shift+Alt+A), the page's own
  keys (Alt+Shift+O, F8, Ctrl+F) and the tool's own: it is not an AltGr combination. Ctrl+Alt+A was rejected: AltGr+A is a letter on
  Polish layouts. Edge's own use of this chord (search tabs) does not apply: the app's pages turn browser accelerator keys off unless developer features are on (`AppPageLockdown`). Not tested on a real keyboard.
- `view.followChanges` "Follow Changes", View menu `_Follow Changes` (checked while on); **no default gesture** (it is a switch for a
  while, reached from the panel, the menu and the palette). Both are in the palette like every registry command.

### The scroll signal (what the shell reports to `NoteUserActivity(Scrolling)`)

- **Editor page (editor and preview, one signal):** a new throttled page-to-host event `view.userActive` (`{ docId }`, M9, at most one per second, no key, position or
  content), through `protocol.ts`, `catalogue.ts` and `gen:bridge` (generated C#, schema, goldens `view.userActive.event.json`). The page sends it from capture
  listeners for `wheel`, `pointerdown`, `keydown` and `touchmove` on its root. It reports **input, not scroll position**, on purpose: a scroll that Folio or the page makes
  (a reload keeping its place, go-to-first-mark) raises none of these, so follow's own work never holds follow. `BridgeSession` turns it into `DocumentTabViewModel.UserActive`
  and the window into `Follow.NoteUserActivity(Scrolling)`. Keys count too (navigating by keyboard is the user's own navigation).
- **Isolated HTML view (no bridge, windowed WebView2: the host cannot see the wheel in the browser's child window):** while follow is on, `HtmlPreviewView.SetScrollWatch`
  reads `[scrollX, scrollY]` once a second on the WebView2 thread (the same `ReadScrollAsync` script and 250 ms timeout the view already runs for
  keeping its place on a reload). A change that Folio did not make raises `UserScrolled` on the UI thread; the baseline is reset by every load, outline reveal and
  scroll restore. No script runs in the page while follow is off. A page that scrolls itself (an animation, an auto-scroll) holds follow like a user would; accepted.
  Not covered: a page with scripts disabled (the read gets nothing) and the PDF view of a LaTeX tab (no signal; a switch away from it is the user's to see).

### Go to the first change mark

New `editor.action` value **`firstChange`** (`EditorActions.FirstChange`), through `protocol.ts` (doc comment), the page handler in `main.ts` and the host constant; no schema or
generated C# change, since `action` is a string. `WindowViewModel` sends it from `Follow.Switched` when `GoToFirstChangeMark` is true (a tab that was open: the write was applied
as a marked reload). The page goes to the first mark of the document in **every shown view** (the editor and the preview of a split tab): `session.goToChangeMark(1, first)`
(`stepRun` from line 0) and `preview.goToMark(1, first)` (index 0). It does not need the page's focus, so it never asks for it. The reload that makes the marks may still be on
its way when the action arrives (follow switches right after the tab handled the event), so the page looks again every 150 ms for up to 3 s when there is no mark yet.
For a tab follow **just opened** nothing is sent: a new tab has no marks (nothing changed under it yet), so there is nothing to go to; the document is shown from the top.

### Announcements

`Follow.Announced` is raised as a UI Automation **notification** on the window's automation peer (`RaiseNotificationEvent`, `MostRecent` processing): polite, needs no visible or
focused element, so it works with the panel closed and never moves focus or activates the window. The panel also shows the text ("Following: opened a.md") as plain text.

### Tests and what was not verified

App.Wpf `ActivityPanelTests` (named pane, ordered named rows, filter, Follow switch and Open through UI Automation patterns, brushes in the three Fluent themes, menu/column structure,
every control named, row buttons out of the tab order); ViewModels (first-change request for a tab that was open and none for a new one, the page's `view.userActive` through
`BridgeSession`, the commands and the unique shortcut, the focus region order); Playwright (`firstChange` in raw and rendered, also for marks that arrive after it; `view.userActive` only from
the user's input and throttled; neither a host reload nor go-to-mark sends it); FlaUI `ActivityFeedUiTests` (three outside writes listed newest first, Open, Follow opens and selects a new tab, then an
open one, Follow off stops it; no Folio window is the foreground window, plus the suite's foreground guard). Not verified: a real screen reader reading the notification; real wheel input
(Playwright sends wheel and key events to the page; the real WebView2 child window was not driven); the isolated HTML view's scroll poll against a real page (no automated test; the code
path is the existing `ReadScrollAsync`); Ctrl+Shift+A and Ctrl+Enter on a real keyboard; the panel at high contrast and large interface scale.
