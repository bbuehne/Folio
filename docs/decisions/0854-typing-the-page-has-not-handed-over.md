# 0854. Text typed into the page reaches Core, also when opening, closing or saving goes wrong

- **Status:** Accepted (revisit)
- **Date:** 2026-12-21
- **Task:** folio-yzu.3
- **Builds on:** [ADR 0120](0120-monaco-model-is-a-view-of-core-lines.md), [ADR 0132](0132-flush-and-hash-check-before-every-save.md), [ADR 0513](0513-reopen-from-core-keeps-keystrokes.md)

## Context

Core owns the text and the page reports edits (`doc.changed`). Between the two there were times when an edit was thrown away in silence:

- A failed `doc.open` was only logged. The page attached its model before it told the preview and outline, so when one of those threw, or
  the host stopped waiting, a live editor stayed on screen. Its edits were ignored: the tab stayed clean, Save had nothing to save, closing
  did not ask, and hot exit had nothing.
- An edit made right behind an open, but handled before the news of its success, was ignored. Save then waited 3 x 5 s and said that the
  document "kept changing".
- A change of the read-only state or the language during the load never reached the page.
- Closing a tab or window and exiting looked only at Core's dirty flag. Typing just before Ctrl+W was lost without a question. The exit
  took its snapshot first and ignored every later change.

## Decision

**In the page**, a view that listens to the document (preview, outline, find bar) can fail without failing the open or the edit; the error
is reported to the log. An open that does throw closes the document, so the editor is empty and read-only.

**In the host** (`BridgeSession.OpenFailure.cs`):

1. An edit on a model whose open is not confirmed yet is kept and applied when the confirmation comes. Every `doc.open` version now lies
   2^20 above the last one seen, so an edit's base version tells for certain which model it was made on.
2. A failed open is tried once more. The page's text is read first and folded into Core as ADR 0513 does it.
3. If it fails again, the window shows why in place of the page, the page is told to be read-only, and its text is read once more. Typing
   that still arrives is taken from the page's text.
4. Save asks such a page what it holds. "No such document" means Core's text is all there is, and the save goes on. If the page cannot
   say, nothing is written and a message says so.
5. When an edit's event never arrives (5 s), Save reads the page's text and saves that, instead of giving up.
6. The read-only state and the language are sent again after the open when they changed during it.

**Closing and exiting** (`CloseGuard`, `SessionCoordinator`):

7. Before a tab close, window close or exit decides anything, every page involved is asked for its last edits, all at once. The wait is 1 s,
   or 5 s for a document over 5 million characters, whose page has to hash all its text to answer.
8. When a page does not answer in that time, the user is asked: "The editor does not answer ... Close anyway?" The answer decides. A tab that
   is dirty anyway goes into the normal unsaved-changes question instead.
9. After the exit write the pages are asked again and the tabs compared with what was written. If one changed, the session is written again
   (at most 5 times). With hot exit off, the new change is asked about first.

## Consequences

- Closing waits for the pages. They normally answer within milliseconds; a hung page costs at most the bound and one question.

- A page that cannot open a document is never left editable. The tab keeps its text; closing and opening the document again is the way back.
- A save during a page load waits for the load, at most 5 s.
- If the page's text cannot be read at all, typing can still be missing. Then a message says so.
- No bridge message changed.

## Platforms

- **Logic:** ViewModels (`BridgeSession`) and the web layer. The shell only shows the failure text and hides the page.
- **Platform services:** none.
- **macOS:** same; a port shows `OpenFailure` in place of its web view.
- **iOS companion (iPhone, iPad):** same rules if it edits through the page.
- **Data and protocol:** no change; versions are 64-bit integers, and the gap stays far inside JavaScript's safe integers.
- **Web layer:** plain TypeScript, no WebView2 API.
- **Linux (later):** same.

## Alternatives considered

- **Reload the whole page after a failure:** it loses the model that may hold the typing, and a fault in a view would just repeat.
- **Block every save while a page has failed:** the user could not save text that Folio does have.

## References

- SPEC 5.1, 5.3; ARCHITECTURE 4.2, 4.3; folio-yzu.3
