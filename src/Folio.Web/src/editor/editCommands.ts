/**
 * The page side of the Edit menu's commands (folio-tdo, ADR 0851): `editor.edit` from the host runs Undo, Redo, Cut, Copy, Paste
 * or Select All in the pane the keyboard is in (or was in last), and `view.state.edit` tells the host what they can do.
 *
 * The page never touches the system clipboard here. A host menu or palette gives the page no user activation, so neither
 * `document.execCommand('copy')` nor the async clipboard API is allowed; WebView2 also blocks script clipboard reads. So `copy`
 * answers the text Monaco itself would put on the clipboard (`plainTextToCopy`, the rules of Monaco 0.58's
 * `ViewModel.getPlainTextToCopy` and `clipboardUtils.getDataToCopy`), the host writes it, and `paste` inserts the text the host
 * read through Monaco's own paste (`editor.trigger(source, 'paste', ...)`), which spreads lines over multiple cursors, makes one
 * undo stop and writes the model's line ending. Undo and Redo call what Monaco's Undo and Redo commands end in (the model's
 * `undo()` / `redo()`, nothing for a read-only editor): those commands pick the *focused* editor, and while a host menu is
 * open the page has no focus. Nothing here imports Monaco; `monacoAdapter.ts` implements {@link EditEditorPort}.
 */
import type { EditCommand, EditPane, EditorEditPayload, EditorEditResult, EditorEditState, TextRange, ViewMode } from '../bridge/protocol';

/** The Monaco editor the commands drive: the main editor, or the diff's or version view's editor while one is open. */
export interface EditEditorPort {
  /** False while no model is shown. */
  hasModel(): boolean;
  /** Monaco's `readOnly` option of this editor. */
  readOnly(): boolean;
  canUndo(): boolean;
  canRedo(): boolean;
  undo(): void;
  redo(): void;
  /** Selects the whole model, as Monaco's Select All. */
  selectAll(): void;
  /** The selections in model coordinates, primary first (Monaco's `getSelections()`). */
  selections(): readonly TextRange[];
  lineContent(line: number): string;
  lineMaxColumn(line: number): number;
  /** The text of `range`, with CRLF line breaks when `crlf`, else the model's own. */
  valueInRange(range: TextRange, crlf: boolean): string;
  /** The model's EOL (`\n` or `\r\n`). */
  eol(): string;
  /** Monaco's `emptySelectionClipboard` option (copying with no selection copies the line). */
  emptySelectionClipboard(): boolean;
  /** Monaco's own paste (`trigger(source, 'paste', { text, pasteOnNewLine, multicursorText })`). */
  paste(text: string, pasteOnNewLine: boolean, multicursorText: readonly string[] | null): void;
  /** Enters the text at the selections as typing does: brackets close, a line break indents, a tab indents. */
  type(text: string): void;
  /** Monaco's own cut of the selections (`trigger(source, 'cut')`): a whole line for an empty selection. Not the clipboard. */
  cut(): void;
  focus(): void;
}

/** The rendered view (Markdown preview, CSV/TSV table) the commands drive. */
export interface EditPreviewPort {
  /** True when text is selected inside the rendered view. */
  hasSelection(): boolean;
  /** The selected text as plain text, or undefined when none. */
  selectedText(): string | undefined;
  /** True when a copy of the selection is the host's Copy as Rich Text (the Markdown preview, ADR 0620). */
  copiesRichText(): boolean;
  /** Selects everything the rendered view shows. */
  selectAll(): void;
}

/** What Monaco would put on the clipboard for the editor's selections. */
export interface CopyData {
  readonly text: string;
  /** One part per selection when there are several (Monaco's `multicursorText`), else null. */
  readonly multicursorText: readonly string[] | null;
  /** A single empty selection copied its whole line (Monaco pastes such text on a new line above the cursor). */
  readonly isFromEmptySelection: boolean;
}

const compareRanges = (a: TextRange, b: TextRange): number => a.startLine - b.startLine || a.startColumn - b.startColumn || a.endLine - b.endLine || a.endColumn - b.endColumn;
const isEmpty = (r: TextRange): boolean => r.startLine === r.endLine && r.startColumn === r.endColumn;

/**
 * The text Monaco copies for the editor's selections (Monaco 0.58 `getPlainTextToCopy` + `getDataToCopy`): ranges in document
 * order; with `emptySelectionClipboard` an empty selection copies its whole line and a line break (once per line); several parts
 * are joined with the model's EOL. On Windows Monaco copies with CRLF line breaks (`forceCrlf`). Undefined when nothing would be
 * copied (only empty selections and `emptySelectionClipboard` off).
 */
export function plainTextToCopy(editor: EditEditorPort, forceCrlf: boolean): CopyData | undefined {
  if (!editor.hasModel()) return undefined;
  const selections = editor.selections();
  if (selections.length === 0) return undefined;
  const emptyClipboard = editor.emptySelectionClipboard();
  const ranges = [...selections].sort(compareRanges);
  const hasEmpty = ranges.some(isEmpty);
  const hasNonEmpty = ranges.some((r) => !isEmpty(r));
  if (!hasNonEmpty && !emptyClipboard) return undefined;
  const newLine = forceCrlf ? '\r\n' : editor.eol();
  const parts: string[] = [];
  if (hasEmpty && emptyClipboard) {
    let previousLine = 0;
    for (const range of ranges) {
      if (isEmpty(range)) {
        if (range.startLine !== previousLine) {
          parts.push(editor.valueInRange({ startLine: range.startLine, startColumn: 1, endLine: range.startLine, endColumn: editor.lineMaxColumn(range.startLine) }, forceCrlf) + newLine);
        }
      } else {
        parts.push(editor.valueInRange(range, forceCrlf));
      }

      previousLine = range.startLine;
    }
  } else {
    for (const range of ranges) if (!isEmpty(range)) parts.push(editor.valueInRange(range, forceCrlf));
  }

  const first = selections[0];
  return {
    text: parts.length === 1 ? (parts[0] ?? '') : parts.join(editor.eol()),
    multicursorText: parts.length === 1 ? null : parts,
    isFromEmptySelection: emptyClipboard && selections.length === 1 && first !== undefined && isEmpty(first),
  };
}

export interface EditCommandDeps {
  /** The open document's id, or undefined. */
  readonly docId: () => string | undefined;
  /** The pane the keyboard is in, or was in last (see `main.ts`). */
  readonly pane: () => EditPane;
  /** The editor the commands act on now. */
  readonly editor: () => EditEditorPort;
  readonly preview: EditPreviewPort;
  /** Copy with CRLF line breaks, as Monaco does on Windows (true in WebView2; a macOS port passes false, ADR 0851). */
  readonly forceCrlf: boolean;
}

/** Runs `editor.edit` and computes `view.state.edit`. */
export class EditCommands {
  readonly #deps: EditCommandDeps;
  /** What the last menu Copy or Cut answered, so a menu Paste of the same text pastes as Monaco would after its own copy. */
  #lastCopy: CopyData | undefined;

  constructor(deps: EditCommandDeps) {
    this.#deps = deps;
  }

  /** `view.state.edit`: what the commands can do now. */
  state(): EditorEditState {
    const pane = this.#deps.pane();
    const editor = this.#deps.editor();
    const has = editor.hasModel();
    const readOnly = !has || editor.readOnly();
    return {
      pane,
      canUndo: !readOnly && editor.canUndo(),
      canRedo: !readOnly && editor.canRedo(),
      readOnly,
      hasSelection: pane === 'preview' ? this.#deps.preview.hasSelection() : has && editor.selections().some((r) => !isEmpty(r)),
    };
  }

  /** `editor.edit`. Another document's request does nothing (`target: 'none'`). */
  run(payload: EditorEditPayload): EditorEditResult {
    if (payload.docId !== this.#deps.docId()) return { target: 'none' };
    if (payload.command === 'type') return this.#type(payload.text ?? '');
    return this.#deps.pane() === 'preview' ? this.#runInPreview(payload.command) : this.#runInEditor({ ...payload, command: payload.command });
  }

  /**
   * Always the editor's: it was typed for the text, whatever pane the page calls the last one. It leaves the focus alone: the shell
   * gives the page the keyboard after it. WebKit takes no keys for a text field that got the focus before the page had the keyboard.
   */
  #type(text: string): EditorEditResult {
    const editor = this.#deps.editor();
    if (!editor.hasModel() || editor.readOnly() || text === '') return { target: 'none' };
    editor.type(text);
    return { target: 'editor' };
  }

  #runInPreview(command: EditCommand): EditorEditResult {
    const preview = this.#deps.preview;
    switch (command) {
      case 'copy': {
        if (!preview.hasSelection()) return { target: 'preview' };
        if (preview.copiesRichText()) return { target: 'preview', richCopy: true };
        const text = preview.selectedText();
        return text === undefined || text === '' ? { target: 'preview' } : { target: 'preview', text };
      }
      case 'selectAll':
        preview.selectAll();
        return { target: 'preview' };
      default:
        // Undo, Redo, Cut and Paste edit the source; the rendered view has none of them.
        return { target: 'none' };
    }
  }

  #runInEditor(payload: EditorEditPayload & { command: Exclude<EditCommand, 'type'> }): EditorEditResult {
    const editor = this.#deps.editor();
    if (!editor.hasModel()) return { target: 'none' };
    const writable = !editor.readOnly();
    switch (payload.command) {
      case 'undo':
        if (!writable) return { target: 'none' };
        editor.undo();
        return { target: 'editor' };
      case 'redo':
        if (!writable) return { target: 'none' };
        editor.redo();
        return { target: 'editor' };
      case 'selectAll':
        editor.selectAll();
        editor.focus();
        return { target: 'editor' };
      case 'copy': {
        const data = plainTextToCopy(editor, this.#deps.forceCrlf);
        this.#lastCopy = data;
        return data === undefined ? { target: 'editor' } : { target: 'editor', text: data.text };
      }
      case 'cut': {
        if (!writable) return { target: 'none' };
        const data = plainTextToCopy(editor, this.#deps.forceCrlf);
        // The host put `expectText` on the clipboard: cut only what it holds, never text the user selected since.
        if (data === undefined || payload.expectText === undefined || data.text !== payload.expectText) return { target: 'none' };
        this.#lastCopy = data;
        editor.cut();
        return { target: 'editor' };
      }
      case 'paste': {
        const text = payload.text;
        if (!writable || text === undefined || text === '') return { target: 'none' };
        const memory = this.#lastCopy?.text === text ? this.#lastCopy : undefined;
        editor.paste(text, memory?.isFromEmptySelection ?? false, memory?.multicursorText ?? null);
        editor.focus();
        return { target: 'editor' };
      }
    }
  }
}

/**
 * The pane the Edit menu acts on, as find decides it (findCommands.ts `resolvePane`): the diff's or version view's editor while one
 * is shown; Raw has only the editor and Rendered only the rendered view; in Split the pane the keyboard was in last (the editor
 * before the page has seen any).
 */
export function resolveEditPane(mode: ViewMode, editorViewOpen: boolean, lastPane: EditPane | undefined): EditPane {
  if (editorViewOpen || mode === 'raw') return 'editor';
  if (mode === 'rendered') return 'preview';
  return lastPane ?? 'editor';
}

/** Two `view.state.edit` values are the same (the page sends a `view.state` for this alone only when it changed). */
export function sameEditState(a: EditorEditState | undefined, b: EditorEditState | undefined): boolean {
  if (a === undefined || b === undefined) return a === b;
  return a.pane === b.pane && a.canUndo === b.canUndo && a.canRedo === b.canRedo && a.readOnly === b.readOnly && a.hasSelection === b.hasSelection;
}
