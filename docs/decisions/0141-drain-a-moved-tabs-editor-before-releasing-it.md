# 0141. A moved tab's old editor hands over its last edits before it is disposed

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-72m.10, folio-72m.28

## Context

ADR 0130 recreates a tab's editor when the tab moves to another window. The old WebView is disposed and the new one opens from Core's text.

The page sends every edit as a `doc.changed` event at the moment it happens (ADR 0120). The host handles that event later, on the UI thread. So an edit typed just before a move can still be on its way when the move disposes the old page. Disposing the WebView then drops it, which loses a keystroke.

The same applies to a hidden editor that the live-editor cap evicts.

ADR 0130 also released editors by *tab*: `ReleaseAsync(tab)` removed "the tab's live editor". Once a tab can have an old editor that is still releasing and a new one in another window, releasing by tab can dispose the wrong one.

## Decision

**Drain, then dispose.**

- `BridgeSession.DrainAsync(timeout)` sends `doc.flush` and waits until Core reached the version in the reply.
  - The page sends its reply after every `doc.changed` it already emitted (same queue), so this guarantees those edits are in Core.
  - The timeout is 2 s (`EditorHostOptions.DrainTimeout`).
  - It never shows UI. If the page does not answer, Core keeps what it has and a warning is logged.
- `EditorHostService.ReleaseAsync(TabEditor editor, bool drain)` releases one *editor*, not a tab:
  - It stops being the tab's live editor at once, so the tab can get a new editor immediately.
  - With `drain`, it is hidden, drained while still in its old window, then unplaced and disposed.
  - A second release returns the first release's task (`TabEditor.Releasing`).
- Which releases drain:
  - **Drained** (the tab stays open): a moved tab, an editor found in another window by `Acquire`, a cap eviction.
  - **Not drained** (the text is gone or the app is ending): a closed tab, a window's remaining tabs when it closes, service shutdown.

**Telling a move from a close.**

- The view models remove the tab from its window before adding it to the target. When the source window's `WindowEditorHost` sees the tab leave, it cannot yet tell a move from a close.
- So it only hides the editor and decides on the next dispatcher turn.
- By then a move has already started a drained release, through one of two paths:
  - `IWindowManager.TabMoved` calls `WindowEditorHost.ReleaseMovedTab`;
  - or the target window showed the tab, and `EditorHostService.Acquire` released the old editor.
- Anything still unreleased then is a closed tab, and it is disposed without draining.
- This keeps close as fast as before. The existing test `Closing_a_tab_disposes_its_editor...` passes unchanged.

**A window closed by its last tab moving out stays alive, hidden, until the drain ends.**

- `WindowManager.CloseWindow` hides the window, waits for `WindowEditorHost.WhenDrainedAsync()`, then closes it.
- Destroying the window's HWND would kill the page mid-drain.

## Consequences

- A move costs one `doc.flush` round trip on the old page (milliseconds), in parallel with the new page's start. The old WebView lives that much longer.
- **Trailing view state may be lost.** The page sends `view.state` after a short trailing delay. A view state change in the last few hundred milliseconds before a move can be lost; text cannot. The final view state is not flushed: the protocol has no request for it.
- **Edit ordering.** An edit drained into Core after the new page was built reaches the new page as a host edit (ADR 0122), or as a reopen from Core when it overlaps the new page's open (ADR 0131). Page and Core end equal either way.
- **Page undo history** is still lost on a move (ADR 0130).

## Tests

`TabEditorTests.A_tab_moved_to_another_window_gets_a_new_editor_there_with_Cores_text_view_state_and_its_last_edit`:

- types through DevTools and moves the tab in the same turn;
- checks that Core has the keystroke, the new page equals Core, the page is scrolled to the saved caret line (line 300 is rendered, line 1 is not), the old WebView is disposed, and no "did not confirm" warning was logged;
- merges back and checks the same in the first window.

## References

- ADR 0120, 0122, 0130, 0131, 0140.
