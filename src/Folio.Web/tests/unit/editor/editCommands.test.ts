import { describe, expect, it, vi } from 'vitest';
import type { DocOpenPayload, EditorEditState, EditPane, TextRange, ViewStatePayload } from '../../../src/bridge/protocol';
import { EditCommands, type EditEditorPort, type EditPreviewPort, plainTextToCopy, resolveEditPane, sameEditState } from '../../../src/editor/editCommands';
import { EditorSession, type SessionEvents } from '../../../src/editor/session';
import { FakeEditor } from './fakeEditor';

const r = (startLine: number, startColumn: number, endLine: number, endColumn: number): TextRange => ({ startLine, startColumn, endLine, endColumn });

/** An in-memory editor with Monaco's paste and cut rules that the tests need (lines, one EOL, selections, undo stacks). */
class FakeEditEditor implements EditEditorPort {
  lines: string[];
  eolText: '\n' | '\r\n';
  sel: TextRange[] = [r(1, 1, 1, 1)];
  ro = false;
  model = true;
  emptyClipboard = true;
  undoStack = 0;
  redoStack = 0;
  readonly pastes: { text: string; pasteOnNewLine: boolean; multicursorText: readonly string[] | null }[] = [];
  readonly typed: string[] = [];
  cuts = 0;
  focused = 0;
  undos = 0;
  redos = 0;

  constructor(text: string, eol: '\n' | '\r\n' = '\n') {
    this.lines = text.split(/\r\n|\r|\n/);
    this.eolText = eol;
  }

  hasModel(): boolean {
    return this.model;
  }
  readOnly(): boolean {
    return this.ro;
  }
  canUndo(): boolean {
    return this.undoStack > 0;
  }
  canRedo(): boolean {
    return this.redoStack > 0;
  }
  undo(): void {
    this.undos++;
  }
  redo(): void {
    this.redos++;
  }
  selectAll(): void {
    const last = this.lines.length;
    this.sel = [r(1, 1, last, (this.lines[last - 1] ?? '').length + 1)];
  }
  selections(): readonly TextRange[] {
    return this.sel;
  }
  lineContent(line: number): string {
    return this.lines[line - 1] ?? '';
  }
  lineMaxColumn(line: number): number {
    return this.lineContent(line).length + 1;
  }
  valueInRange(range: TextRange, crlf: boolean): string {
    const out: string[] = [];
    for (let line = range.startLine; line <= range.endLine; line++) {
      const content = this.lineContent(line);
      const from = line === range.startLine ? range.startColumn - 1 : 0;
      const to = line === range.endLine ? range.endColumn - 1 : content.length;
      out.push(content.slice(from, to));
    }

    return out.join(crlf ? '\r\n' : this.eolText);
  }
  eol(): string {
    return this.eolText;
  }
  emptySelectionClipboard(): boolean {
    return this.emptyClipboard;
  }
  type(text: string): void {
    this.typed.push(text);
  }
  paste(text: string, pasteOnNewLine: boolean, multicursorText: readonly string[] | null): void {
    this.pastes.push({ text, pasteOnNewLine, multicursorText });
  }
  cut(): void {
    this.cuts++;
  }
  focus(): void {
    this.focused++;
  }
}

class FakePreview implements EditPreviewPort {
  selected: string | undefined;
  rich = false;
  allSelected = 0;
  hasSelection(): boolean {
    return this.selected !== undefined && this.selected !== '';
  }
  selectedText(): string | undefined {
    return this.selected;
  }
  copiesRichText(): boolean {
    return this.rich && this.hasSelection();
  }
  selectAll(): void {
    this.allSelected++;
  }
}

function setup(text = 'alpha\nbeta\ngamma', eol: '\n' | '\r\n' = '\n'): { editor: FakeEditEditor; preview: FakePreview; commands: EditCommands; pane: { value: EditPane } } {
  const editor = new FakeEditEditor(text, eol);
  const preview = new FakePreview();
  const pane = { value: 'editor' as EditPane };
  const commands = new EditCommands({ docId: () => 'd1', pane: () => pane.value, editor: () => editor, preview, forceCrlf: true });
  return { editor, preview, commands, pane };
}

describe('plainTextToCopy (Monaco 0.58 getPlainTextToCopy)', () => {
  it('copies a selection with CRLF line breaks on Windows', () => {
    const editor = new FakeEditEditor('alpha\nbeta\ngamma');
    editor.sel = [r(1, 3, 2, 3)];
    expect(plainTextToCopy(editor, true)).toEqual({ text: 'pha\r\nbe', multicursorText: null, isFromEmptySelection: false });
    expect(plainTextToCopy(editor, false)?.text).toBe('pha\nbe');
  });

  it('copies the whole line and a line break for an empty selection', () => {
    const editor = new FakeEditEditor('alpha\nbeta');
    editor.sel = [r(2, 3, 2, 3)];
    expect(plainTextToCopy(editor, true)).toEqual({ text: 'beta\r\n', multicursorText: null, isFromEmptySelection: true });
  });

  it('copies nothing for empty selections when emptySelectionClipboard is off', () => {
    const editor = new FakeEditEditor('alpha');
    editor.emptyClipboard = false;
    expect(plainTextToCopy(editor, true)).toBeUndefined();
  });

  it('joins several selections in document order with the model EOL and keeps them as multicursor text', () => {
    const editor = new FakeEditEditor('alpha\nbeta\ngamma');
    editor.sel = [r(3, 1, 3, 3), r(1, 1, 1, 3)];
    expect(plainTextToCopy(editor, true)).toEqual({ text: 'al\nga', multicursorText: ['al', 'ga'], isFromEmptySelection: false });
  });

  it('copies one line once for two empty cursors on it, next to a non-empty selection', () => {
    const editor = new FakeEditEditor('alpha\nbeta');
    editor.sel = [r(1, 2, 1, 2), r(1, 4, 1, 4), r(2, 1, 2, 3)];
    expect(plainTextToCopy(editor, true)?.multicursorText).toEqual(['alpha\r\n', 'be']);
  });
});

describe('EditCommands in the editor', () => {
  it('undoes and redoes through the model, and not in a read-only editor', () => {
    const { editor, commands } = setup();
    expect(commands.run({ docId: 'd1', command: 'undo' })).toEqual({ target: 'editor' });
    expect(commands.run({ docId: 'd1', command: 'redo' })).toEqual({ target: 'editor' });
    expect([editor.undos, editor.redos]).toEqual([1, 1]);
    editor.ro = true;
    expect(commands.run({ docId: 'd1', command: 'undo' })).toEqual({ target: 'none' });
    expect(commands.run({ docId: 'd1', command: 'redo' })).toEqual({ target: 'none' });
    expect([editor.undos, editor.redos]).toEqual([1, 1]);
  });

  it('answers the copy text and never cuts or pastes for copy', () => {
    const { editor, commands } = setup();
    editor.sel = [r(1, 1, 1, 6)];
    expect(commands.run({ docId: 'd1', command: 'copy' })).toEqual({ target: 'editor', text: 'alpha' });
    expect(editor.cuts).toBe(0);
  });

  it('copies in a read-only editor (the help documents) but does not cut or paste there', () => {
    const { editor, commands } = setup();
    editor.ro = true;
    editor.sel = [r(1, 1, 1, 6)];
    expect(commands.run({ docId: 'd1', command: 'copy' })).toEqual({ target: 'editor', text: 'alpha' });
    expect(commands.run({ docId: 'd1', command: 'cut', expectText: 'alpha' })).toEqual({ target: 'none' });
    expect(commands.run({ docId: 'd1', command: 'paste', text: 'x' })).toEqual({ target: 'none' });
    expect([editor.cuts, editor.pastes.length]).toEqual([0, 0]);
  });

  it('cuts only while the selection still copies to the text the host put on the clipboard', () => {
    const { editor, commands } = setup();
    editor.sel = [r(1, 1, 1, 6)];
    expect(commands.run({ docId: 'd1', command: 'cut', expectText: 'alph' })).toEqual({ target: 'none' });
    expect(commands.run({ docId: 'd1', command: 'cut' })).toEqual({ target: 'none' });
    expect(editor.cuts).toBe(0);
    expect(commands.run({ docId: 'd1', command: 'cut', expectText: 'alpha' })).toEqual({ target: 'editor' });
    expect(editor.cuts).toBe(1);
  });

  it('types text the host kept in the editor, also while the rendered view is the last pane, and not in a read-only one', () => {
    for (const last of ['editor', 'preview'] as const) {
      const { editor, commands, pane } = setup();
      pane.value = last;
      expect(commands.run({ docId: 'd1', command: 'type', text: 'ab\n' })).toEqual({ target: 'editor' });
      expect([editor.typed, editor.focused, editor.pastes.length]).toEqual([['ab\n'], 0, 0]); // the shell moves the focus
      expect(commands.run({ docId: 'd1', command: 'type' })).toEqual({ target: 'none' });
      expect(commands.run({ docId: 'other', command: 'type', text: 'x' })).toEqual({ target: 'none' });
      editor.ro = true;
      expect(commands.run({ docId: 'd1', command: 'type', text: 'x' })).toEqual({ target: 'none' });
      expect(editor.typed).toHaveLength(1);
    }
  });

  it('pastes the host text through Monaco paste, focused, as text from another program', () => {
    const { editor, commands } = setup();
    expect(commands.run({ docId: 'd1', command: 'paste', text: 'one\r\ntwo' })).toEqual({ target: 'editor' });
    expect(editor.pastes).toEqual([{ text: 'one\r\ntwo', pasteOnNewLine: false, multicursorText: null }]);
    expect(editor.focused).toBe(1);
    expect(commands.run({ docId: 'd1', command: 'paste', text: '' })).toEqual({ target: 'none' });
    expect(commands.run({ docId: 'd1', command: 'paste' })).toEqual({ target: 'none' });
  });

  it('pastes a multi-cursor menu copy back one part per cursor, and a whole-line copy on a new line, as Monaco after its own copy', () => {
    const { editor, commands } = setup();
    editor.sel = [r(1, 1, 1, 3), r(2, 1, 2, 3)];
    const copied = commands.run({ docId: 'd1', command: 'copy' });
    expect(copied.text).toBe('al\nbe');
    commands.run({ docId: 'd1', command: 'paste', text: 'al\nbe' });
    expect(editor.pastes.at(-1)).toEqual({ text: 'al\nbe', pasteOnNewLine: false, multicursorText: ['al', 'be'] });

    editor.sel = [r(3, 2, 3, 2)];
    expect(commands.run({ docId: 'd1', command: 'copy' }).text).toBe('gamma\r\n');
    commands.run({ docId: 'd1', command: 'paste', text: 'gamma\r\n' });
    expect(editor.pastes.at(-1)).toEqual({ text: 'gamma\r\n', pasteOnNewLine: true, multicursorText: null });
    // Other text on the clipboard since: plain paste again.
    commands.run({ docId: 'd1', command: 'paste', text: 'other' });
    expect(editor.pastes.at(-1)).toEqual({ text: 'other', pasteOnNewLine: false, multicursorText: null });
  });

  it('selects all and focuses the editor', () => {
    const { editor, commands } = setup();
    expect(commands.run({ docId: 'd1', command: 'selectAll' })).toEqual({ target: 'editor' });
    expect(editor.sel).toEqual([r(1, 1, 3, 6)]);
    expect(editor.focused).toBe(1);
  });

  it('ignores another document and an editor without a model', () => {
    const { editor, commands } = setup();
    expect(commands.run({ docId: 'other', command: 'undo' })).toEqual({ target: 'none' });
    editor.model = false;
    expect(commands.run({ docId: 'd1', command: 'copy' })).toEqual({ target: 'none' });
    expect(editor.undos).toBe(0);
  });
});

describe('EditCommands in the rendered view', () => {
  it('copies rich text in the Markdown preview, plain text in the table, nothing without a selection', () => {
    const { preview, commands, pane } = setup();
    pane.value = 'preview';
    expect(commands.run({ docId: 'd1', command: 'copy' })).toEqual({ target: 'preview' });
    preview.selected = 'Cell A\tCell B';
    expect(commands.run({ docId: 'd1', command: 'copy' })).toEqual({ target: 'preview', text: 'Cell A\tCell B' });
    preview.rich = true;
    expect(commands.run({ docId: 'd1', command: 'copy' })).toEqual({ target: 'preview', richCopy: true });
  });

  it('selects all in the rendered view; undo, redo, cut and paste do nothing there', () => {
    const { editor, preview, commands, pane } = setup();
    pane.value = 'preview';
    expect(commands.run({ docId: 'd1', command: 'selectAll' })).toEqual({ target: 'preview' });
    expect(preview.allSelected).toBe(1);
    for (const command of ['undo', 'redo', 'cut', 'paste'] as const) {
      expect(commands.run({ docId: 'd1', command, text: 'x', expectText: 'x' })).toEqual({ target: 'none' });
    }

    expect([editor.undos, editor.redos, editor.cuts, editor.pastes.length]).toEqual([0, 0, 0, 0]);
  });
});

describe('EditCommands state', () => {
  it('reports undo, redo, read-only and the selection of the pane', () => {
    const { editor, preview, commands, pane } = setup();
    expect(commands.state()).toEqual({ pane: 'editor', canUndo: false, canRedo: false, readOnly: false, hasSelection: false });
    editor.undoStack = 1;
    editor.sel = [r(1, 1, 1, 2)];
    expect(commands.state()).toEqual({ pane: 'editor', canUndo: true, canRedo: false, readOnly: false, hasSelection: true });
    editor.ro = true;
    editor.redoStack = 1;
    expect(commands.state()).toEqual({ pane: 'editor', canUndo: false, canRedo: false, readOnly: true, hasSelection: true });
    pane.value = 'preview';
    expect(commands.state().hasSelection).toBe(false);
    preview.selected = 'x';
    expect(commands.state().hasSelection).toBe(true);
  });

  it('resolves the pane as find does', () => {
    expect(resolveEditPane('raw', false, 'preview')).toBe('editor');
    expect(resolveEditPane('rendered', false, 'editor')).toBe('preview');
    expect(resolveEditPane('rendered', true, 'preview')).toBe('editor');
    expect(resolveEditPane('split', false, undefined)).toBe('editor');
    expect(resolveEditPane('split', false, 'preview')).toBe('preview');
  });

  it('compares states field by field', () => {
    const a: EditorEditState = { pane: 'editor', canUndo: true, canRedo: false, readOnly: false, hasSelection: false };
    expect(sameEditState(a, { ...a })).toBe(true);
    expect(sameEditState(a, { ...a, canRedo: true })).toBe(false);
    expect(sameEditState(undefined, undefined)).toBe(true);
    expect(sameEditState(a, undefined)).toBe(false);
  });
});

describe('EditorSession view.state.edit (ADR 0851)', () => {
  const open: DocOpenPayload = { docId: 'd1', displayName: 'a.md', languageId: 'markdown', newLineEol: 'lf', content: 'one', version: 1, readOnly: false };
  type Sent = { [K in keyof SessionEvents]: { type: K; payload: SessionEvents[K] } }[keyof SessionEvents];

  function sessionWith(state: { value: EditorEditState }): { session: EditorSession; editor: FakeEditor; viewStates: () => ViewStatePayload[] } {
    const editor = new FakeEditor();
    editor.autoRender = true;
    const sent: Sent[] = [];
    const session = new EditorSession(editor, {
      emit: (type, payload) => sent.push({ type, payload } as Sent),
      setRenderState: () => undefined,
      viewStateDelayMs: 10,
      editState: () => state.value,
    });
    return { session, editor, viewStates: () => sent.flatMap((s) => (s.type === 'view.state' ? [s.payload] : [])) };
  }

  it('carries the edit state in view.state and sends one more only when it changed', async () => {
    const state = { value: { pane: 'editor', canUndo: false, canRedo: false, readOnly: false, hasSelection: false } as EditorEditState };
    const { session, viewStates } = sessionWith(state);
    session.open(open);
    await vi.waitFor(() => {
      expect(viewStates()).toHaveLength(1);
    });
    expect(viewStates()[0]?.edit).toEqual(state.value);

    session.noteEditState(); // unchanged: nothing
    await new Promise((resolve) => setTimeout(resolve, 40));
    expect(viewStates()).toHaveLength(1);

    state.value = { ...state.value, canUndo: true };
    session.noteEditState();
    session.noteEditState(); // coalesced into one
    await vi.waitFor(() => {
      expect(viewStates()).toHaveLength(2);
    });
    await new Promise((resolve) => setTimeout(resolve, 40));
    expect(viewStates()).toHaveLength(2);
    expect(viewStates()[1]?.edit?.canUndo).toBe(true);
  });

  it('notes the edit state after an edit of the model', async () => {
    const state = { value: { pane: 'editor', canUndo: false, canRedo: false, readOnly: false, hasSelection: false } as EditorEditState };
    const { session, editor, viewStates } = sessionWith(state);
    session.open(open);
    await vi.waitFor(() => {
      expect(viewStates()).toHaveLength(1);
    });
    state.value = { ...state.value, canUndo: true };
    editor.model?.userEdit([{ range: r(1, 4, 1, 4), text: '!' }]);
    await vi.waitFor(() => {
      expect(viewStates()).toHaveLength(2);
    });
    expect(viewStates()[1]?.edit?.canUndo).toBe(true);
  });
});
