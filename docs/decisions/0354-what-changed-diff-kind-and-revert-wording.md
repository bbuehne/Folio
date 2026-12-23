# 0354. "What changed" reuses the diff view as kind `reload`; accepting is allowed and is worded as reverting

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.7. Builds on ADR 0350, 0351.
- **Amended by:** [ADR 0868](0868-revert-single-changes-from-history.md): a third kind, `history`, with the same revert wording.

## Decision

- `DiffView.openReload(docId, previousText)` shows the previous text (left, caption `Before the reload`) against the live model (right, `Your buffer`). It shares `#show`
  with `diff.open`, so it has the same layout, keyboard (F8, Shift+F8, Alt+Enter, Alt+Shift+Enter, Escape), recompute and stale-answer rules. The toolbar title is `What changed`
  instead of `Changes`; `data-folio-diff-kind="reload"` is set on the pane.
- **Accept stays available.** Taking the left side into the buffer means putting the pre-reload text back, which discards the agent's change in the buffer. That is an ordinary user
  edit: one undo step, one `doc.changed` with origin `user`, the buffer becomes dirty (it now differs from disk), saving stays explicit. It is a real and useful action (an agent
  overwrote something the user wanted) and the undo covers a mistake, so hiding it would only remove a capability. The wording makes the direction clear: the buttons read
  `Revert change` and `Revert all` with titles "Put the text from before the reload back into your buffer ... you can undo it". The action ids (`accept`, `acceptAll`) and shortcuts are unchanged.
  Opening a `disk` diff afterwards (`diff.open`) restores the `Accept` wording.
- **Reporting.** `diff.state` carries `kind: 'reload'` (ADR 0352) for open, hunk count changes and close; `disk` diffs omit it as before. The diff is never opened for a document
  that is not open (`not_found`), and a `doc.open` closes it with `documentReplaced` as usual.
- **Opening is not an edit** (tested: no `doc.changed`), and the bar hides when the diff opens (ADR 0356).

## Not decided here

A change of line endings only shows "No differences" (ADR 0351). A reload that only changed terminators sends no edit at all (`BridgeSession` sees no LF-text difference), so there is no bar for it either.
