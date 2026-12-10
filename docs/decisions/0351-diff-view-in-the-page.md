# 0351. Diff view in the page: Monaco diff editor over the live model, Folio's own accept, replaces the panes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.6. Bridge side: ADR 0350.

## Context

The page must show the disk text against the buffer and let the user take disk hunks into the buffer (SPEC 5.4). Monaco 0.58.0 (pinned, ADR 0121) has a diff
editor; its `monaco-editor/esm/vs/editor/standalone/browser/standaloneEditor.js` exports `createDiffEditor`, and the diff widget was already inside the editor
chunk (ADR 0121 noted it). Checked against the 0.58.0 `monaco.d.ts` in `node_modules`: `createDiffEditor`, `IDiffEditorOptions`, `getLineChanges()` (the
`ILineChange` list), `onDidUpdateDiff`, `goToDiff`, `renderMarginRevertIcon`, `originalEditable`, `ignoreTrimWhitespace`, `hideUnchangedRegions`.

## Decision

- **The modified side is the live model.** `DiffView` (`src/editor/diffView.ts`) passes the Raw editor's own `ITextModel` to the diff editor. No copy. Typing,
  undo and the `doc.changed` stream (session.ts) are untouched. The original side is a separate model made from `diskText` with the buffer's language;
  `originalEditable: false`. When the Raw editor's model goes away (a new `doc.open`), `onDidChangeModel` closes the view first, so the diff editor never holds a
  disposed model.
- **Per-hunk accept is Folio's own, not Monaco's revert arrow.** `renderMarginRevertIcon: false`. Accept takes `getLineChanges()` and `hunkEdit` (`diffHunks.ts`,
  pure, no Monaco) builds one whole-line edit that replaces the buffer's lines with the disk's lines, inserts disk-only lines or deletes buffer-only lines
  (with one line break, so no empty line is left). It runs as one `pushEditOperations` batch between two `pushStackElement()` calls: one undo step, one
  `doc.changed`, origin `user`. Accept all builds the edits of every hunk and applies them as one batch, so lines outside hunks keep their bytes (ADR 0120);
  two insertions that land on the same point are merged into one edit (`hunkEdits`), because the order of equal-position edits is not part of the batch
  contract. Reasons for not using the built-in arrow: it has no accept-all, no keyboard path, no one-batch guarantee we can test, and it would be a second way
  to edit. Accept is disabled in read-only documents.
- **Line-change conventions** (checked in `toLineChanges` of the 0.58.0 widget and encoded in `diffHunks.ts`): an insertion has `originalEndLineNumber 0` with the line
  *before*; a deletion has `modifiedEndLineNumber 0` with the line *before*.
- **Whitespace counts.** `ignoreTrimWhitespace: false`, so accept-all makes the buffer equal to the disk text (tested). `hideUnchangedRegions` is on
  (3 lines of context) so a long document shows its changes.
- **Stale answers.** After any edit of the buffer the diff editor recomputes asynchronously. `DiffView` marks the view stale (`data-folio-diff-state="computing"`),
  and an accept waits for the next `onDidUpdateDiff` (or 4 s, then uses the last answer) so a second click never uses hunks for old text. The first report to
  the host (`diff.state`) is made only after the real disk text has been compared.
- **Layout.** The view replaces the editor, splitter and preview panes in every mode (Raw, Rendered, Split); the mode itself is unchanged (`ViewLayout.diffPane`,
  `setDiffOpen`). The editor pane is only hidden, never removed (as for modes), so closing returns to exactly the same state and focus goes back to the Raw
  editor. Split mode shows no preview while the diff is open: two side-by-side Monaco panes plus a preview would not fit a normal window, and the preview of
  a buffer under review adds nothing. The preview is hidden, not torn down; whether it keeps rendering while hidden was not checked for this view (it is the same `hidden` mechanism the other modes use).
- **Keyboard (all tested).** F8 and Shift+F8: next and previous change, wrapping; Alt+Enter: accept the current change; Alt+Shift+Enter: accept all; Escape:
  close. F8 and Alt+Enter are caught in the capture phase of the diff pane, because a first version with a bubbling listener never saw F8 (Monaco stops that key before it bubbles; the cause inside Monaco was not traced); Escape
  bubbles, so a Monaco widget that uses it (the find widget) keeps it. The toolbar has the same five actions as buttons with `aria-keyshortcuts`, a
  `role="toolbar"`, a polite live status ("Change 2 of 5", "No differences"). Focus goes to the modified editor on open. The "current" change is the one
  navigated to or under the caret and has a line highlight. Monaco's own diff review keys (F7) are not touched and were not tested.
- **Themes.** Monaco gets light, dark and high contrast through the existing global theme (ADR 0124); the toolbar and current-line highlight use CSS custom
  properties per `data-folio-theme` (`diff.css`). The e2e theme test checks the Monaco theme class and the toolbar colours for all three; the screenshots were
  looked at by eye, but no pixel baseline was added.
- **CSP and workers.** No new worker, no `eval`: the one editor worker computes the diff. The first e2e test asserts no console errors and no blocked requests while the view opens.
- **Bundle.** The diff editor was already in the editor chunk. `DiffView`, `diffHunks` and the CSS add about 10 kB to it (3,706,970 to 3,717,177 bytes, ungzipped,
  measured on the same tree before and after). Nothing else loads lazily; there is nothing heavy to defer.

## Consequences

- Limits: Monaco's diff computation stops after 5 s (`maxComputationTime` default) and for files above 50 MB (`maxFileSize`); a stopped computation falls back to a
  coarser diff, which is still a correct set of hunks. The 120,000-line e2e case (about 4 MB) finished well within that; larger or more different files were not measured.
- Moved-code detection is off (Monaco default). The inline revert buttons of the gutter are off on purpose.
- The line diff ignores line terminators (ADR 0350).
- Verified only in Chromium through Playwright with a fake host. The real WebView2 app was not run for this task; the pane is not reachable from the app until
  folio-e33.5 and e33.7 call `BridgeSession.OpenDiffAsync`.
- A Monaco upgrade must re-run `diff.spec.ts` and `diffHunks.test.ts` and re-check the `ILineChange` conventions.

## Alternatives considered

- **Monaco's revert arrows as the accept action.** See above.
- **Show the diff inside the Raw pane next to the preview in Split mode.** Three panes; rejected for width.
- **A separate tab or window for the diff.** The diff must act on the open document's model; a second WebView would need its own model and a second edit
  stream. Rejected.
- **A copy of the buffer as the modified model.** Would break undo and need a sync path back. Rejected (the task's rule).
