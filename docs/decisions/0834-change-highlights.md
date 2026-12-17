# 0834. Lasting change marks: keep, navigate and count what an outside write changed

- **Status:** Accepted (2026-12-17; owner decision q42, the rest the orchestrator's, revisit)
- **Date:** 2026-12-17
- **Tasks:** folio-d64.2 (epic folio-d64)
- **Extends:** [ADR 0352](0352-reload-edit-contract-and-page-local-what-changed.md) (reload highlight contract, "What changed"),
  [ADR 0353](0353-change-highlight-look-fade-reduced-motion-themes.md) (look, 1.8 s fade, reduced motion, themes),
  [ADR 0355](0355-changed-lines-and-block-intersection.md) (changed line runs, block intersection in the rendered view),
  [ADR 0370](0370-csv-table-reload-highlight.md) (CSV rows); conventions of [ADR 0351](0351-diff-view-in-the-page.md) (F8)

## Context

Folio already marks what an outside write changed: after a `doc.applyEdits` with reason `reload` and `highlight: true`,
the raw view marks the changed lines and the rendered view the top-level blocks (and CSV rows) whose source lines intersect
the changed runs, with a tint that fades over 1.8 s; a "What changed" bar opens a diff of exactly that reload. (Issue
folio-d64.2 was filed without noticing this; this record narrows it to what is missing.)

What is missing for watching an agent:

1. The marks last 1.8 s. A user reading elsewhere, or in another window, never sees them.
2. There is no way to go from one marked change to the next.
3. A deletion between two blocks marks nothing in the rendered view (ADR 0355's stated limit).
4. Nothing says how many places changed, and there is no command to clear marks.

## Decision

### Decided (orchestrator)

- **Same pipeline.** The line runs (ADR 0355), the block intersection and the CSV row mapping (ADR 0370) are reused as they
  are. Only how long the marks stay, how they are navigated and the deletion marker are added. Raw and rendered views
  behave the same way.
- **Persistent marks** use the same classes and theme variables as ADR 0353, without the fade (a steady, lighter tint
  plus the margin bar); a new mark arriving still plays the existing 1.8 s fade first, then settles to the steady mark.
  Reduced motion: no fade, the steady mark at once.
- **Deletion marker.** In the rendered view, a run that falls between two blocks (a deletion) puts a thin dashed separator
  between them, labelled "Content removed here" for screen readers. The raw view already marks the line.
- **Navigation.** F8 / Shift+F8 go to the next / previous marked change in the view that has focus (raw lines or
  rendered blocks), wrapping; the target is scrolled into view with the reader's other positions unchanged. In the raw
  view F8 already belongs to nothing else outside the diff view; inside the diff view its existing meaning wins.
  Escape (when nothing else uses it) and "Clear change marks" (View menu, command palette) clear the marks.
- **Count.** A polite live announcement once per write ("4 places changed outside Folio") and the count in the status bar
  while marks are shown.
- **When marks are dropped regardless of the owner's choice:** the user edits the document (their own typing makes old
  line numbers wrong for raw marks; rendered marks of untouched blocks stay), the tab is reloaded from disk with Revert,
  or the document is replaced (`doc.open`).
- **Setting:** `editor.changeMarks` with the owner's choice as the default and the other options available, plus "Off"
  (only the existing 1.8 s flash).
- **Scope:** Markdown and CSV rendered views and the raw editor, as today. Not the isolated HTML view or the LaTeX PDF view
  (unchanged; noted in the docs).

### Owner decision (2026-12-17, q42)

**Marks stay until the next outside write.** The marks of a write replace those of the previous write; Escape or
"Clear change marks" remove them earlier. This is the default of `editor.changeMarks` (`untilNextWrite`); the setting also
offers `untilCleared` (marks add up) and `fade` (the 1.8 s flash only, as before this record).

## Consequences

- Marks that add up can cover much of a document an agent rewrites wholesale; the count says so, and Clear resets.
- With the default (`untilNextWrite`) a new write replaces all marks, so raw marks never outlive their own write. With
  `untilCleared` raw line marks are kept valid across later outside writes by mapping them through each reload's edits
  (the same line-diff edits ADR 0344 applies); a mark whose lines a later reload deleted is dropped.
- Tests: unit tests for mark mapping across reloads and for the deletion separator; Playwright for persistence, F8 in both
  views, Escape/Clear, the count, reduced motion and themes; a FlaUI smoke; screenshots.

## Alternatives considered

- **A second, block-level highlight system driven by the patch's "built" blocks** (this record's first draft): duplicates
  ADR 0355 and disagrees with it on moved blocks. Rejected.


## Addendum 2026-12-17: the page side (folio-d64.2.1, Accepted (revisit))

Built in `src/Folio.Web` (`editor/changeMarks.ts`, `session.ts`, `monacoAdapter.ts`, `render/preview.ts`, `main.ts`, `changed.css`).

### Bridge (versioned through `protocol.ts`, regenerated C#, golden files)

- `EditorSettings.changeMarks?: 'untilNextWrite' | 'untilCleared' | 'fade'` (C# `ChangeMarksMode`), in `bridge.hello` and
  `settings.changed`. Optional; absent means `untilNextWrite`. The shell task (folio-d64.2.2) maps `editor.changeMarks` to it.
  ("Off" of the ADR text is the same as `fade`: only the 1.8 s flash is left.)
- `changeMarks.count` (W->H event, M9): `{ docId, count }`. Sent when the number of marked places changes, including to 0
  (cleared, typed over, Revert, `doc.open`, document closed). In `fade` mode nothing is counted and nothing is sent.
- Clearing from the host reuses `editor.action` with `action: 'clearChangeMarks'` (no new message).
- Goldens: `changeMarks.count.event.json`, `settings.changed.event.change-marks.json`, `editor.action.event.clear-change-marks.json`.
  Changing `EditorSettings` touches the generated `BridgeRecords.g.cs`, `EditorSession` and `main.ts` on the page and the host's
  settings builder (the field stays null until folio-d64.2.2 fills it).

### How the modes work

One state (`MarksState`: merged line runs, the `fresh` runs of the newest write, `rawVisible`, mode, generation) is held by
`ChangeMarkTracker` in the session and drawn by both views, so they cannot disagree.

- `untilNextWrite`: a write with `highlight: true` replaces all marks with its own runs (ADR 0355 line runs, unchanged).
- `untilCleared`: the old runs are mapped through the new write's edits (`mapRunsThroughEdits`: both edges of a run are moved
  through the edits like a sticky range; a run whose lines were all deleted has no extent left and is dropped) and the new runs
  are merged in. The same mapping follows other host edits (an accepted hunk, Replace in Files).
- `fade`: today's behaviour: the runs live 1.8 s, nothing is counted.
- A new write's runs are `fresh` for 1.8 s (the tracker's timer): drawn with the existing fade (`-new`), then they settle to the
  steady mark (lighter tint `--folio-changed-tint-steady`, the margin bar). Reduced motion (OS or host flag): steady at once.
  Forced colors and high contrast as in ADR 0353 (outline instead of tint).
- Raw view: Monaco decorations (`folio-host-mark`, `folio-host-mark-new`; `fade` keeps `folio-host-change`). Rendered view:
  `folio-changed` plus `folio-changed-steady`/`-new` on blocks and CSV rows, drawn as a function of the runs and the shown render
  (marks wait for the render of the document's current version; an element that no longer qualifies loses its mark).

### Dropped when

The user types, pastes, undoes or redoes: raw marks go; a rendered mark stays unless the edit touched its lines (the other runs
are moved by the edit). A document with no rendered view (not Markdown/CSV/TSV) loses every mark then. `doc.applyEdits` with reason
`revert` clears; `doc.open` or closing clears. Escape and `clearChangeMarks` clear.

### Deletion separator

`separatorSlots(runs, blocks)`: a run that shares a line with no block and lies between two blocks puts one
`<div class="folio-removed-marker" role="separator" aria-label="Content removed here">` in front of the following block. It has no
height, padding or border, so the margins around it collapse through it and no block moves (the dashed line is its `::before`).
The patcher walks siblings, so the separators are taken out right before each patch and put back after it. Limit: a run before the
first or after the last block, or a deletion whose line run lands on a block (a pure deletion marks "the line it started at", ADR
0355, so deleting whole lines directly above a block marks that block instead) draws no separator. Not extended to CSV rows.

### Keys

- F8 / Shift+F8: a capture listener on the window (`main.ts`) routes to the pane that holds the focus (the preview pane, else the
  editor pane, else the view mode). It does nothing while the diff or version view is open: those take F8 in their own pane capture
  and keep their meaning. Raw: the caret goes to the start of the next/previous run (`stepRun`, wrapping) and the line is revealed
  only when it is out of view. Rendered: `stepMark` over the marks in document order, continuing from the last one, else from the top
  of the view; wraps; `scrollIntoView({block: 'nearest'})`; a marked block takes focus (`tabindex=-1` added while marked), a
  separator is announced. F8 is not forwarded to the host.
- Escape: bubble-phase listeners on the editor and preview panes, only when `defaultPrevented` is false (Monaco's widgets and
  multi-cursor, the find bar and the "What changed" bar take theirs first) and only when there is a mark to clear.

### Accessibility

Marked blocks and rows get `aria-describedby` to one hidden element "Changed outside Folio" (not set when the element has its own).
One polite live region (`#folio-live-announcer`, outside the panes) says "4 places changed outside Folio" once per write
(`places` = runs of that write; 1: "1 place changed outside Folio"), and "Content removed here" when F8 stops at a separator.

## Addendum: the shell side (folio-d64.2.2)

Built on the page side above; status of this ADR stays Accepted (revisit).

- **Setting** `editor.changeMarks` (`untilNextWrite` default, `untilCleared`, `fade`) in `FolioSettings.Editor.ChangeMarks`, stored as the lower-case
  name like the other enums (read case-insensitively; an unknown value falls back to the default with a diagnostic). It uses the bridge's
  `ChangeMarksMode` so the two cannot drift. `EditorHostContext.MapSettings` fills `EditorSettings.changeMarks`, so the page gets it in
  `bridge.hello` and in `settings.changed`. The Settings card is a three-choice radio row on the Files page, in the group "When a file
  changes on disk", right under Reload automatically (not on the Editor page: it belongs with the reload it follows). There is no separate
  "Off": it is `fade`, as in the page addendum.
- **Commands** `view.nextChange`, `view.previousChange`, `view.clearChangeMarks` (View menu, access keys `t`, `v`, `m`; palette). They send
  `editor.action` with `nextChange`, `previousChange` and `clearChangeMarks`. `nextChange` / `previousChange` are new values of the same
  string field (no new message; unknown values are ignored by older pages, and the schema and protocol doc comment list them).
  They are enabled whenever a tab is open: with no marks the page does nothing, and refreshing the enabled state on every count change
  would need a tab-to-registry link that the other commands do not have.
- **The F8 rule.** F8 and Shift+F8 stay the page's own keys. The two commands carry them as `ScopedGesture` with the scope "in the document"
  (`FolioCommand.DocumentScope`), never as `DefaultGesture`. Only a `DefaultGesture` becomes a WPF key binding and an entry of the page's
  `forwardedShortcuts`; so the shell binds no F8 and the page's key router forwards none. A forwarded F8 would (a) step twice, because the
  router's window capture listener runs after the one in `main.ts` on the same node (`stopPropagation` does not stop it), and (b) take F8
  from the diff and version views, whose pane listeners run after the window's. The menu shows the scoped gesture as its text and as the UIA
  accelerator key; the palette shows "F8 (in the document)". The page's `editor.action` handler goes through the same `stepChangeMark`
  function as the key (so a diff or version view that is open ignores it too). Keys pressed while the sidebar or another WPF control
  has the keyboard do nothing; the menu and palette work from anywhere. A test fails if any command gets F8 as a default gesture.
- **Status bar.** The page's `changeMarks.count` goes to `DocumentTabViewModel.ChangeMarkCount` through `BridgeSession` (the count of
  another document id is ignored); the status item reads the active tab, so a tab switch shows that tab's count (the page sends 0 when its
  document closes or `doc.open` clears). In `fade` the host shows nothing even if a count arrives (the mode may change while marks exist).
  Releasing the page resets the count to 0. Text "N changes" ("1 change"), accessible name "Changes from outside Folio: N"; hidden at 0.
