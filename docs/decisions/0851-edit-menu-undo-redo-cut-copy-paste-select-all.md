# 0851. Edit menu: Undo, Redo, Cut, Copy, Paste and Select All routed to the focused surface

- **Status:** Accepted (revisit)
- **Date:** 2026-12-20
- **Task:** folio-tdo phase 2 (owner q66: all six commands; docs/design/menu-reorganisation.md section 4)

## Context

Phase 1 put Copy as Rich Text, Copy Path and Find in Edit and left the access keys U, R, T, C, P, A free. Users expect the six
standard commands there. Folio has four kinds of surface that can hold the keyboard: the shell's own WPF text boxes (palette,
find bars, Settings, Find in Files, dialogs), the editor page (Monaco, and the rendered Markdown or CSV view inside it, ADR 0170),
an HTML document's isolated view (user content, never a bridge, ADR 0400), and a LaTeX document's PDF view.

Facts checked against monaco-editor 0.58.0 as pinned (its own `editor.api.d.ts` and ESM source in `node_modules`):
`ITextModel.canUndo()/canRedo()/undo()/redo()` are public; Monaco's Undo and Redo commands end in `editor.getModel().undo()`
(nothing for a read-only editor) but pick the *focused* editor first (`coreCommands.js`, `EditorOrNativeTextInputCommand`);
`ICodeEditor.trigger(source, 'paste', { text, pasteOnNewLine, multicursorText })` and `trigger(source, 'cut')` go straight to the
editor's view model (`codeEditorWidget.js`), honour `readOnly`, make one undo stop, and spread lines over cursors when the line
count equals the cursor count (`multiCursorPaste: 'spread'`); inserted line breaks are normalized to the model's EOL
(`pieceTreeTextBuffer.js`); the copy text comes from `getPlainTextToCopy` (empty selection copies the line plus a line break,
CRLF on Windows, parts joined with the model EOL). A host menu click gives the page no user activation, so the page can neither
`execCommand('copy')` nor use the async clipboard API, and WebView2 blocks script clipboard reads.

## Decision

- Six ViewModels commands `edit.undo`, `edit.redo`, `edit.cut`, `edit.copy`, `edit.paste`, `edit.selectAll` at the top of Edit.
  Their keys (Ctrl+Z, Ctrl+Y, Ctrl+X, Ctrl+C, Ctrl+V, Ctrl+A) are **scoped gestures** (`FolioCommand.EditingScope`, "in the
  document and text boxes"): shown in the menu and palette, never bound or forwarded, so Monaco, the views and the text boxes keep
  handling the keys exactly as before and nothing runs twice.
- **Routing** (`EditCommands`, `DocumentTabViewModel.EditView`):

  | Keyboard in | Undo / Redo | Cut / Paste | Copy | Select All |
  | --- | --- | --- | --- | --- |
  | Shell text box (`ITextInputEditing`, WPF `ApplicationCommands` on the tracked `TextBoxBase`/`PasswordBox`) | box | box | box | box |
  | Monaco (Raw, Split editor pane; the diff's or version view's editor) | `editor.edit`, model `undo()`/`redo()` | `editor.edit`; host writes/reads clipboard text | `editor.edit` text, host writes it | `editor.edit` |
  | Rendered Markdown (page preview) | off | off | Copy as Rich Text (quiet when nothing is selected, as Ctrl+C) | page selects the article |
  | Rendered CSV/TSV table | off | off | selection as plain text | page selects the table |
  | HTML isolated view (Rendered, or Split with the view last focused) | off | off | Copy as Rich Text (ADR 0623) | constant script `UserContentScripts.SelectAll` in the copy's isolated world |
  | LaTeX PDF view | off | off | off (no copy or selection path exists) | off |

  The shell text box is tracked from its own focus events (kept while focus is in a menu, dropped when it goes to a web view or
  anywhere else) because WPF keeps a text box as the window's logical focus after Win32 focus moves into a web view's child window.
- **Bridge (additive, v1):** `view.state` gains optional `edit` (`pane`, `canUndo`, `canRedo`, `readOnly`, `hasSelection`); the
  page sends a `view.state` for it alone only when it changed, within the usual view-state delay. New H->W request `editor.edit`
  (`command`, `text` for paste, `expectText` for cut) answering `target` (`editor`, `preview`, `none`) and, for copy, `text` or
  `richCopy`. Cut is copy, then the host writes the clipboard, then `cut` with `expectText`: the page deletes only while its copy
  text still equals what the clipboard holds. A menu paste of text the last menu copy produced uses that copy's
  `multicursorText` and whole-line flag, as Monaco does after its own copy. Enum fallbacks: unknown `pane` reads `editor`, unknown
  `target` reads `none`. The bridge stays exposed to app pages only; the HTML view gets no channel.
  *(2026-12-27, folio-kgc.26: `editor.edit` also has `type`, which is no menu command: text the shell kept while the page was
  opening, entered in the source editor character by character as typing, whatever pane is in use. It does not move the focus. The Mac shell uses it, ADR 0850.)*
- **Enablement:** Undo/Redo need the page's `canUndo`/`canRedo` and a writable document; Cut/Paste a writable document (host
  `IsReadOnly` or page `readOnly`, e.g. the help documents); Copy in a rendered view needs a selection; a page older than M9 (no
  `edit`) leaves the page's commands off. Opening Edit re-reads the six commands (the text box state changes without an event).

## Consequences

- Menu and palette users get the standard commands; keyboard behaviour is unchanged.
- Paste from the menu is text only: an image on the clipboard is pasted by Ctrl+V in the page (ADR 0244), not by Edit > Paste.
- A menu paste after a *keyboard* copy in Monaco does not know Monaco's private clipboard metadata, so a whole-line copy made with
  Ctrl+C pastes inline from the menu (as text from another program would), not on a new line. Known limitation.
- Edit > Copy in Monaco writes plain text only (no syntax-coloured HTML as Monaco's own Ctrl+C may add).
- The PDF view has no Edit commands until it gets a text layer and a copy path (no Beads task yet; not requested).

## Platforms

- **Logic:** routing and enablement in ViewModels (`EditCommands`, `DocumentTabViewModel.Editing`, `BridgeSession.Edit`); copy
  text, paste and undo in the web layer (`editor/editCommands.ts`, no Monaco import); the shell only tracks its text boxes.
- **Platform services:** clipboard text through `IClipboard` (WPF `Clipboard` today); focused text input through
  `ITextInputEditing` (WPF `ApplicationCommands` today).
- **macOS:** the six commands map to the standard Edit menu items; text fields take them through the responder chain
  (`ITextInputEditing` becomes a responder-chain check); `NSPasteboard` behind `IClipboard`; the page passes `forceCrlf: false`.
- **iOS companion (iPhone, iPad):** desktop only; the system edit menu and keyboard shortcuts of the viewer apply there.
- **Data and protocol:** nothing stored; the bridge change is additive and OS-neutral (line breaks in copy text follow the
  platform flag, not a Windows type).
- **Web layer:** no WebView2 API: the page never touches the clipboard, so it works the same in WKWebView.
- **Linux (later):** same as macOS for text fields; `forceCrlf: false`.

## Alternatives considered

- **Bind Ctrl+Z etc. as window key bindings:** would steal the keys from WebView2 and text boxes or run them twice. Rejected.
- **`editor.trigger(source, 'undo')` / `'editor.action.selectAll'`:** those are multi-commands that act on the focused editor; with
  a WPF menu open the page has no focus, so they may do nothing or act on the DOM. We call what they end in instead.
- **Page writes the clipboard (`execCommand('copy')`, `navigator.clipboard`):** needs user activation or focus the page does not
  have during a host menu click. Rejected.
- **Cut in one request (page deletes, host then writes):** a busy clipboard would lose the text from the clipboard while it left
  the document (only Undo would bring it back). Rejected for copy-then-cut with `expectText`.

## References

- SPEC 5.1 (editing), 5.8 (copy); ADR 0023 (bridge contract), 0170 (view modes), 0244 (paste image), 0400 (isolated HTML view),
  0620 to 0623 (Copy as Rich Text), 0815 (scoped gestures), 0824 (find routing), 0842 (ports).
- docs/design/menu-reorganisation.md section 4; Beads folio-tdo.
- monaco-editor 0.58.0 package: `esm/vs/editor/editor.api.d.ts` (`ITextModel.canUndo`, `ICodeEditor.trigger`),
  `esm/vs/editor/browser/widget/codeEditor/codeEditorWidget.js` (`trigger`, `_paste`, `_cut`), `esm/vs/editor/browser/coreCommands.js`
  (Undo, Redo, Select All), `esm/vs/editor/common/viewModel/viewModelImpl.js` (`getPlainTextToCopy`),
  `esm/vs/editor/browser/controller/editContext/clipboardUtils.js`.
