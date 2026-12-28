import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { BridgeRequestError } from '../../../src/bridge/client';
import type { DocChangedPayload, DocOpenPayload, ErrorReportPayload, TextEdit, ViewMode } from '../../../src/bridge/protocol';
import { lfSha256 } from '../../../src/bridge/text';
import type { RenderState } from '../../../src/renderState';
import { DEFAULT_SETTINGS, type DocumentObserver, EditorSession, type SessionEvents } from '../../../src/editor/session';
import { FakeEditor } from './fakeEditor';

type Sent = { [K in keyof SessionEvents]: { type: K; payload: SessionEvents[K] } }[keyof SessionEvents];

const openPayload: DocOpenPayload = {
  docId: 'd1',
  displayName: 'mixed.md',
  languageId: 'markdown',
  newLineEol: 'crlf',
  content: 'one\r\ntwo\nthree\rfour',
  version: 7,
  readOnly: false,
};

function edit(startLine: number, startColumn: number, endLine: number, endColumn: number, text: string): TextEdit {
  return { range: { startLine, startColumn, endLine, endColumn }, text };
}

function setup(): { editor: FakeEditor; session: EditorSession; sent: Sent[]; states: [RenderState, number][]; modes: ViewMode[] } {
  const editor = new FakeEditor();
  const sent: Sent[] = [];
  const states: [RenderState, number][] = [];
  const modes: ViewMode[] = [];
  const session = new EditorSession(editor, {
    emit: (type, payload) => sent.push({ type, payload } as Sent),
    setRenderState: (state, seq) => states.push([state, seq]),
    onViewMode: (mode) => modes.push(mode),
    viewStateDelayMs: 50,
  });
  return { editor, session, sent, states, modes };
}

const changed = (sent: Sent[]): DocChangedPayload[] => sent.flatMap((s) => (s.type === 'doc.changed' ? [s.payload] : []));
const errors = (sent: Sent[]): ErrorReportPayload[] => sent.flatMap((s) => (s.type === 'error.report' ? [s.payload] : []));

async function rejection(fn: () => unknown): Promise<BridgeRequestError> {
  try {
    await fn();
  } catch (e) {
    if (e instanceof BridgeRequestError) return e;
    throw e;
  }

  throw new Error('expected a BridgeRequestError');
}

describe('EditorSession when something fails during doc.open (ADR 0854)', () => {
  const observer = (over: Partial<DocumentObserver>): DocumentObserver => ({
    opened: () => undefined,
    changed: () => undefined,
    languageChanged: () => undefined,
    closed: () => undefined,
    ...over,
  });
  const make = (editor: FakeEditor, sent: Sent[], o: DocumentObserver): EditorSession =>
    new EditorSession(editor, { emit: (type, payload) => sent.push({ type, payload } as Sent), setRenderState: () => undefined, observer: o });
  const fail = (): never => {
    throw new Error('preview broke');
  };

  it('an observer that throws does not fail the open; typing is still forwarded and the error reported', () => {
    const editor = new FakeEditor();
    const sent: Sent[] = [];
    const session = make(editor, sent, observer({ opened: fail, changed: fail, closed: fail }));
    expect(session.open(openPayload)).toEqual({ version: 7 });
    editor.models[0]?.userEdit([edit(1, 1, 1, 1, 'Y')]);
    expect(changed(sent)).toHaveLength(1);
    expect(errors(sent).some((e) => e.message.includes('preview broke'))).toBe(true);
    expect(session.open({ ...openPayload, version: 20 })).toEqual({ version: 20 }); // closing the old one does not throw either
  });

  it('an open that throws leaves no live document behind', async () => {
    const editor = new FakeEditor();
    const sent: Sent[] = [];
    const session = make(editor, sent, observer({}));
    editor.scrollToEnd = () => {
      throw new Error('no view');
    };
    expect(() => session.open({ ...openPayload, followEnd: true })).toThrow('no view');
    expect(session.current).toBeUndefined();
    expect(editor.model).toBeUndefined();
    expect(editor.options?.readOnly).toBe(true);
    expect((await rejection(() => session.getText('d1'))).code).toBe('not_found');
  });
});

describe('EditorSession doc.open', () => {
  it('creates a model with the resolved language and the document EOL and answers the version', () => {
    const { editor, session } = setup();
    expect(session.open(openPayload)).toEqual({ version: 7 });
    const model = editor.models[0];
    expect(model?.languageId).toBe('markdown');
    expect(model?.eol).toBe('crlf');
    expect(editor.model).toBe(model);
    expect(model?.indentation).toEqual({ tabSize: DEFAULT_SETTINGS.tabSize, insertSpaces: DEFAULT_SETTINGS.insertSpaces, detect: true });
  });

  it('maps unknown language ids to plain text', () => {
    const { editor, session } = setup();
    session.open({ ...openPayload, languageId: 'cobol' });
    expect(editor.models[0]?.languageId).toBe('plaintext');
    session.open({ ...openPayload, languageId: 'LaTeX' });
    expect(editor.models[1]?.languageId).toBe('latex');
  });

  it('goes pending, then complete with view.ready once the editor has rendered', async () => {
    const { editor, session, sent, states } = setup();
    editor.autoRender = false;
    session.open(openPayload);
    expect(states).toEqual([['pending', 1]]);
    editor.render();
    await vi.waitFor(() => {
      expect(states).toEqual([
        ['pending', 1],
        ['complete', 1],
      ]);
    });
    expect(sent).toContainEqual({ type: 'view.ready', payload: { docId: 'd1', surface: 'editor', seq: 1 } });
  });

  it('a superseded open never reports complete', async () => {
    const { editor, session, sent, states } = setup();
    editor.autoRender = false;
    session.open(openPayload);
    session.open({ ...openPayload, version: 9 });
    editor.render();
    await vi.waitFor(() => {
      expect(states.at(-1)).toEqual(['complete', 2]);
    });
    expect(states).not.toContainEqual(['complete', 1]);
    expect(sent.filter((s) => s.type === 'view.ready')).toHaveLength(1);
  });

  it('a later open disposes the previous model and stops forwarding its events', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    const first = editor.models[0];
    session.open({ ...openPayload, version: 20, content: 'new' });
    expect(first?.disposed).toBe(true);
    expect(session.current).toEqual({ docId: 'd1', version: 20 });
    expect(changed(sent)).toEqual([]);
  });

  it('restores the view state and zoom from doc.open', () => {
    const { editor, session } = setup();
    const selections = [{ anchor: { line: 2, column: 1 }, active: { line: 2, column: 3 } }];
    session.open({ ...openPayload, viewState: { cursor: { line: 2, column: 3 }, selections, firstVisibleLine: 1, scrollTop: 40, zoom: 1.5, viewMode: 'raw' } });
    expect(editor.restored).toEqual([{ selections, scrollTop: 40 }]);
    expect(session.zoom).toBe(1.5);
    expect(editor.options?.fontSize).toBe(DEFAULT_SETTINGS.fontSize * 1.5);
  });
});

describe('EditorSession first view.state (folio-72m.26)', () => {
  const viewStates = (sent: Sent[]): unknown[] => sent.flatMap((s) => (s.type === 'view.state' ? [s.payload] : []));
  const order = (sent: Sent[]): string[] => sent.map((s) => s.type);

  it('sends one view.state at 1:1 right after the document renders, before view.ready', async () => {
    const { session, sent } = setup();
    session.open(openPayload);
    expect(viewStates(sent)).toEqual([]); // not before the doc.open reply is out
    await vi.waitFor(() => {
      expect(order(sent)).toContain('view.ready');
    });
    expect(order(sent)).toEqual(['view.state', 'view.ready']);
    expect(viewStates(sent)).toEqual([
      { docId: 'd1', state: { cursor: { line: 1, column: 1 }, selections: [], firstVisibleLine: 1, scrollTop: 0, zoom: 1, viewMode: 'raw' } },
    ]);
  });

  it('reports the restored caret, first visible line and zoom', async () => {
    const { editor, session, sent } = setup();
    const selections = [{ anchor: { line: 2, column: 1 }, active: { line: 2, column: 3 } }];
    editor.snapshot = { selections, firstVisibleLine: 2, scrollTop: 40 };
    session.open({ ...openPayload, viewState: { cursor: { line: 2, column: 3 }, selections, firstVisibleLine: 2, scrollTop: 40, zoom: 1.5, viewMode: 'raw' } });
    await vi.waitFor(() => {
      expect(order(sent)).toContain('view.ready');
    });
    expect(viewStates(sent)).toEqual([
      { docId: 'd1', state: { cursor: { line: 2, column: 3 }, selections, firstVisibleLine: 2, scrollTop: 40, zoom: 1.5, viewMode: 'raw' } },
    ]);
  });

  it('sends again after every reopen (a resync re-sends doc.open) and only for the newest open', async () => {
    const { editor, session, sent } = setup();
    editor.autoRender = false;
    session.open(openPayload);
    session.open({ ...openPayload, version: 9 }); // supersedes the first before it rendered
    editor.render();
    await vi.waitFor(() => {
      expect(order(sent)).toContain('view.ready');
    });
    expect(order(sent)).toEqual(['view.state', 'view.ready']);
    editor.autoRender = true;
    session.open({ ...openPayload, version: 12 });
    await vi.waitFor(() => {
      expect(order(sent).filter((t) => t === 'view.ready')).toHaveLength(2);
    });
    expect(order(sent)).toEqual(['view.state', 'view.ready', 'view.state', 'view.ready']);
  });
});

describe('EditorSession doc.changed', () => {
  it('sends each model event as one doc.changed with consecutive versions', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    const model = editor.models[0];
    model?.userEdit([edit(2, 4, 2, 4, '!')]);
    model?.userEdit([edit(1, 1, 1, 1, '\r\n')]);
    expect(changed(sent)).toEqual([
      { docId: 'd1', baseVersion: 7, version: 8, altVersionId: 8, origin: 'user', changes: [edit(2, 4, 2, 4, '!')] },
      { docId: 'd1', baseVersion: 8, version: 9, altVersionId: 9, origin: 'user', changes: [edit(1, 1, 1, 1, '\r\n')] },
    ]);
  });

  it('keeps Monaco order (end of document first) for multi-cursor edits', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    editor.models[0]?.userEdit([edit(1, 1, 1, 1, 'A'), edit(3, 1, 3, 1, 'B')]);
    expect(changed(sent)[0]?.changes).toEqual([edit(3, 1, 3, 1, 'B'), edit(1, 1, 1, 1, 'A')]);
  });

  it('tags undo and maps the alternative version id back to the version it restores', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    const model = editor.models[0];
    model?.userEdit([edit(1, 4, 1, 4, 'X')]);
    model?.undo();
    const [typed, undone] = changed(sent);
    expect(typed).toMatchObject({ version: 8, altVersionId: 8, origin: 'user' });
    // Undo is a new version (Core applies it) but the state equals version 7: clean again if 7 was saved.
    expect(undone).toMatchObject({ baseVersion: 8, version: 9, altVersionId: 7, origin: 'undo', changes: [edit(1, 4, 1, 5, '')] });
  });

  it('names the state again when undo returns to it after a line-ending switch (ADR 0853)', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    session.setOptions({ docId: 'd1', eol: 'lf' });
    const model = editor.models[0];
    model?.userEdit([edit(1, 4, 1, 4, 'X')]);
    model?.undo();
    // Without a name the page would send the new version (9), and the host could not tell which side of a reload this is.
    expect(changed(sent)[1]).toMatchObject({ version: 9, altVersionId: 7, origin: 'undo' });
  });

  it('never forwards an EOL switch (it would rewrite every terminator in Core) and reports it', async () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    editor.models[0]?.switchEol('lf');
    expect(changed(sent)).toEqual([]);
    expect(errors(sent)[0]?.message).toMatch(/EOL/);
    expect(session.current?.version).toBe(7);
    // The LF view of the text is unchanged, so the flush check still matches Core.
    expect(await session.flush('d1')).toEqual({ version: 7, ...(await lfSha256('one\ntwo\nthree\nfour')) });
  });

  it('switches the model EOL on doc.setOptions.eol without forwarding or reporting it (Change Line Endings, ADR 0221)', async () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    session.setOptions({ docId: 'd1', eol: 'crlf' });
    expect(editor.models[0]?.getText()).toBe('one\r\ntwo\r\nthree\r\nfour');
    expect(changed(sent)).toEqual([]);
    expect(errors(sent)).toEqual([]);
    expect(session.current?.version).toBe(7);
    // Same lines: the LF hash the host compares at save time is unchanged.
    expect(await session.flush('d1')).toEqual({ version: 7, ...(await lfSha256('one\ntwo\nthree\nfour')) });
    // A later EOL switch Monaco makes on its own is still an error.
    editor.models[0]?.switchEol('lf');
    expect(errors(sent)).toHaveLength(1);
  });

  it('keeps forwarding edits after an EOL switch with the next version', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    session.setOptions({ docId: 'd1', eol: 'crlf' });
    editor.models[0]?.userEdit([edit(1, 4, 1, 4, 'X')]);
    expect(changed(sent)).toHaveLength(1);
    expect(changed(sent)[0]).toMatchObject({ baseVersion: 7, version: 8, origin: 'user' });
  });

  it('never forwards a flush (whole-model replace) and reports it', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    editor.models[0]?.flushValue('other');
    expect(changed(sent)).toEqual([]);
    expect(errors(sent)[0]?.message).toMatch(/flush/);
    expect(session.current?.version).toBe(7);
  });
});

describe('EditorSession requests', () => {
  it('doc.flush answers the version and the LF hash of the model', async () => {
    const { editor, session } = setup();
    session.open(openPayload);
    editor.models[0]?.userEdit([edit(3, 6, 3, 6, '\r\nnew')]);
    expect(await session.flush('d1')).toEqual({ version: 8, ...(await lfSha256('one\ntwo\nthree\nnew\nfour')) });
  });

  it('doc.getText answers the model text with its EOL', () => {
    const { session } = setup();
    session.open(openPayload);
    expect(session.getText('d1')).toEqual({ version: 7, content: 'one\r\ntwo\r\nthree\r\nfour' });
  });

  it('answers not_found for another document', async () => {
    const { session } = setup();
    session.open(openPayload);
    expect((await rejection(() => session.getText('x'))).code).toBe('not_found');
    expect((await rejection(() => session.flush('x'))).code).toBe('not_found');
    expect((await rejection(() => session.applyEdits({ docId: 'x', baseVersion: 7, edits: [], reason: 'revert', highlight: false, keepScroll: false }))).code).toBe('not_found');
  });

  it('doc.applyEdits applies at the base version and echoes one doc.changed tagged host', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    const result = session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(1, 1, 1, 4, 'ONE'), edit(4, 1, 4, 5, 'FOUR')], reason: 'reload', highlight: true, keepScroll: false });
    expect(result).toEqual({ version: 8 });
    expect(changed(sent)).toEqual([
      { docId: 'd1', baseVersion: 7, version: 8, altVersionId: 8, origin: 'host', changes: [edit(4, 1, 4, 5, 'FOUR'), edit(1, 1, 1, 4, 'ONE')] },
    ]);
    expect(editor.models[0]?.getLfText()).toBe('ONE\ntwo\nthree\nFOUR');
    // The marked lines of the new text: 'ONE' on line 1 and 'FOUR' on line 4 (ADR 0355), drawn as steady marks that play the fade first.
    expect(editor.marksDrawn.at(-1)).toEqual({
      runs: [
        { start: 1, end: 1 },
        { start: 4, end: 4 },
      ],
      fresh: [
        { start: 1, end: 1 },
        { start: 4, end: 4 },
      ],
      fade: false,
    });
    // A user edit afterwards is tagged user again.
    editor.models[0]?.userEdit([edit(1, 1, 1, 1, 'x')]);
    expect(changed(sent)[1]?.origin).toBe('user');
  });

  // ADR 0357 replaced the old behaviour (put the pre-edit selections and pixel scroll back), which showed other text and
  // moved the caret off its text whenever the edit added or removed lines above the view; Monaco keeps the carets on their
  // text itself, so only the scroll needs help.
  it('doc.applyEdits with keepScroll scrolls to where the first visible line went when lines were added above the view', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    editor.snapshot = { selections: [], firstVisibleLine: 3, scrollTop: 99, firstVisibleOffset: 7 };
    session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(1, 1, 1, 4, 'one\nand\nmore')], reason: 'reload', highlight: false, keepScroll: true });
    expect(editor.scrolledToLine).toEqual([{ line: 5, offsetPx: 7 }]);
    expect(editor.restored).toEqual([]);
    expect(editor.marksDrawn).toEqual([]);
  });

  // Follow end (ADR 0846): a growing log stays at its end while the reader is there, and stops following while they read above.
  it('doc.applyEdits with followEnd scrolls to the new end when the last line was in view', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    editor.atEnd = true;
    editor.snapshot = { selections: [], firstVisibleLine: 2, scrollTop: 40, firstVisibleOffset: 0 };
    session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(4, 5, 4, 5, '\nfive\nsix')], reason: 'reload', highlight: true, keepScroll: true, followEnd: true });
    expect(editor.scrolledToEnd).toBe(1);
    expect(editor.scrolledToLine).toEqual([]);
    expect(editor.models[0]?.getLfText()).toBe('one\ntwo\nthree\nfour\nfive\nsix');
    // The appended lines are the marked change (ADR 0834).
    expect(editor.marksDrawn.at(-1)?.runs).toEqual([{ start: 4, end: 6 }]);
  });

  it('doc.applyEdits with followEnd keeps the place of a view scrolled away from the end, and follows again at the end', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    editor.atEnd = false;
    editor.snapshot = { selections: [], firstVisibleLine: 1, scrollTop: 0 };
    session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(4, 5, 4, 5, '\nfive')], reason: 'reload', highlight: false, keepScroll: true, followEnd: true });
    expect(editor.scrolledToEnd).toBe(0);
    editor.atEnd = true; // the reader went back to the end
    session.applyEdits({ docId: 'd1', baseVersion: 8, edits: [edit(5, 5, 5, 5, '\nsix')], reason: 'reload', highlight: false, keepScroll: true, followEnd: true });
    expect(editor.scrolledToEnd).toBe(1);
  });

  it('doc.applyEdits without followEnd never scrolls to the end', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    editor.atEnd = true;
    session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(4, 5, 4, 5, '\nfive')], reason: 'reload', highlight: false, keepScroll: true });
    expect(editor.scrolledToEnd).toBe(0);
  });

  it('doc.open with followEnd opens at the end unless a view state is restored', () => {
    const { editor, session } = setup();
    session.open({ ...openPayload, followEnd: true });
    expect(editor.scrolledToEnd).toBe(1);
    session.open({ ...openPayload, docId: 'd2', followEnd: true, viewState: { cursor: { line: 1, column: 1 }, selections: [], firstVisibleLine: 1, scrollTop: 30, zoom: 1, viewMode: 'raw' } });
    expect(editor.scrolledToEnd).toBe(1);
    expect(editor.restored.at(-1)?.scrollTop).toBe(30);
  });

  it('doc.applyEdits with keepScroll leaves the scroll alone when nothing above the view moved, at the top, or without keepScroll', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    editor.snapshot = { selections: [], firstVisibleLine: 2, scrollTop: 40, firstVisibleOffset: 2 };
    session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(4, 1, 4, 1, '>')], reason: 'reload', highlight: false, keepScroll: true });
    editor.snapshot = { selections: [], firstVisibleLine: 1, scrollTop: 0 };
    session.applyEdits({ docId: 'd1', baseVersion: 8, edits: [edit(1, 1, 1, 1, 'a\n')], reason: 'reload', highlight: false, keepScroll: true });
    editor.snapshot = { selections: [], firstVisibleLine: 4, scrollTop: 80 };
    session.applyEdits({ docId: 'd1', baseVersion: 9, edits: [edit(1, 1, 1, 1, 'a\n')], reason: 'reload', highlight: false, keepScroll: false });
    expect(editor.scrolledToLine).toEqual([]);
  });

  it('doc.applyEdits with keepScroll puts a first visible line an edit replaced at the start of that edit, without an offset', () => {
    const { editor, session } = setup();
    session.open({ ...openPayload, content: 'a\nb\nc\nd\ne' });
    editor.snapshot = { selections: [], firstVisibleLine: 3, scrollTop: 50, firstVisibleOffset: 9 };
    session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(2, 1, 4, 2, 'X')], reason: 'reload', highlight: false, keepScroll: true });
    expect(editor.scrolledToLine).toEqual([{ line: 2, offsetPx: 0 }]);
  });

  it('doc.applyEdits at another version answers conflict with the current version', async () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    editor.models[0]?.userEdit([edit(1, 1, 1, 1, 'x')]);
    const error = await rejection(() => session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(1, 1, 1, 1, 'y')], reason: 'reload', highlight: false, keepScroll: false }));
    expect(error.code).toBe('conflict');
    expect(error.currentVersion).toBe(8);
    expect(changed(sent)).toHaveLength(1);
  });

  it.each([
    ['a line past the end', [edit(5, 1, 5, 1, 'x')]],
    ['a column past the line end', [edit(1, 5, 1, 5, 'x')]],
    ['start after end', [edit(2, 3, 2, 1, 'x')]],
    ['overlapping ranges', [edit(1, 1, 1, 3, 'x'), edit(1, 2, 1, 4, 'y')]],
    ['two inserts at one point', [edit(1, 2, 1, 2, 'x'), edit(1, 2, 1, 2, 'y')]],
    ['a column of zero', [edit(1, 0, 1, 1, 'x')]],
  ])('doc.applyEdits rejects %s without touching the model', async (_name, edits) => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    const error = await rejection(() => session.applyEdits({ docId: 'd1', baseVersion: 7, edits, reason: 'reload', highlight: false, keepScroll: false }));
    expect(error.code).toBe('bad_request');
    expect(editor.models[0]?.getLfText()).toBe('one\ntwo\nthree\nfour');
    expect(changed(sent)).toEqual([]);
  });

  it('doc.applyEdits accepts touching ranges and an empty batch', () => {
    const { session } = setup();
    session.open(openPayload);
    expect(session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [], reason: 'revert', highlight: false, keepScroll: false })).toEqual({ version: 7 });
    expect(session.applyEdits({ docId: 'd1', baseVersion: 7, edits: [edit(1, 1, 1, 2, 'O'), edit(1, 2, 1, 4, 'NE')], reason: 'revert', highlight: false, keepScroll: false })).toEqual({ version: 8 });
  });
});

describe('EditorSession options, theme, zoom and view state', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('is read-only when doc.open says so, and doc.setOptions can lift it', () => {
    const { editor, session } = setup();
    session.open({ ...openPayload, readOnly: true });
    expect(editor.options?.readOnly).toBe(true);
    expect(editor.options?.ariaLabel).toContain('read-only');
    session.setOptions({ docId: 'd1', readOnly: false });
    expect(editor.options?.readOnly).toBe(false);
  });

  it('takes a new name, for screen readers and for exports', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    session.setOptions({ docId: 'd1', displayName: 'renamed.md' });
    expect(editor.options?.ariaLabel).toBe('renamed.md (editor)');
    expect(session.exportSnapshot('d1').displayName).toBe('renamed.md');
    session.setOptions({ docId: 'd1', wordWrap: true });
    expect(editor.options?.ariaLabel).toBe('renamed.md (editor)');
  });

  it('applies settings, with doc.setOptions overrides winning, and the zoom on top of the font size', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    session.setSettings({ ...DEFAULT_SETTINGS, wordWrap: false, minimap: true, lineNumbers: false, fontSize: 12, fontFamily: 'Consolas' });
    expect(editor.options).toMatchObject({ wordWrap: false, minimap: true, lineNumbers: false, fontSize: 12, fontFamily: 'Consolas' });
    session.setOptions({ docId: 'd1', wordWrap: true, fontSize: 20, languageId: 'json' });
    expect(editor.options).toMatchObject({ wordWrap: true, fontSize: 20 });
    expect(editor.models[0]?.languageId).toBe('json');
    session.setSettings({ ...DEFAULT_SETTINGS, wordWrap: false, fontSize: 12 });
    expect(editor.options).toMatchObject({ wordWrap: true, fontSize: 20 });
    session.zoomBy('in');
    expect(editor.options?.fontSize).toBe(22);
    session.zoomBy('reset');
    expect(editor.options?.fontSize).toBe(20);
  });

  it('ignores doc.setOptions for another document', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    session.setOptions({ docId: 'other', readOnly: true });
    expect(editor.options?.readOnly).toBe(false);
  });

  it('passes the theme to the editor and turns animation off for reduced motion', () => {
    const { editor, session } = setup();
    session.setTheme({ mode: 'dark', accent: '#ff0000', reducedMotion: true });
    expect(editor.theme).toEqual({ mode: 'dark', accent: '#ff0000', reducedMotion: true });
    expect(editor.options?.reducedMotion).toBe(true);
  });

  it('sends a throttled view.state with the zoom after cursor, scroll and zoom changes', () => {
    const { editor, session, sent } = setup();
    session.open(openPayload);
    editor.snapshot = { selections: [{ anchor: { line: 2, column: 1 }, active: { line: 3, column: 2 } }], firstVisibleLine: 2, scrollTop: 19 };
    editor.fireView();
    editor.fireView();
    session.zoomBy('out');
    expect(sent.filter((s) => s.type === 'view.state')).toEqual([]);
    vi.advanceTimersByTime(50);
    const states = sent.filter((s) => s.type === 'view.state');
    expect(states).toEqual([
      {
        type: 'view.state',
        payload: {
          docId: 'd1',
          state: { cursor: { line: 3, column: 2 }, selections: editor.snapshot.selections, firstVisibleLine: 2, scrollTop: 19, zoom: 0.9, viewMode: 'raw' },
        },
      },
    ]);
  });

  it('records doc.saved for the open document only', () => {
    const { session } = setup();
    session.open(openPayload);
    session.saved({ docId: 'x', version: 7, altVersionId: 7 });
    expect(session.lastSaved).toBeUndefined();
    session.saved({ docId: 'd1', version: 7, altVersionId: 7 });
    expect(session.lastSaved).toEqual({ docId: 'd1', version: 7, altVersionId: 7 });
  });

  it('view.reveal moves the caret for the open document only', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    session.reveal({ docId: 'd1', line: 3 });
    session.reveal({ docId: 'x', line: 1 });
    expect(editor.revealed).toEqual([{ line: 3, column: 1 }]);
    expect(editor.revealedRanges).toEqual([]);
  });

  it('view.reveal with an end selects the range (folio-y2u.11); an end column alone is ignored', () => {
    const { editor, session } = setup();
    session.open(openPayload);
    session.reveal({ docId: 'd1', line: 4, column: 7, endLine: 4, endColumn: 13 });
    session.reveal({ docId: 'd1', line: 2, endLine: 3 });
    session.reveal({ docId: 'd1', line: 5, column: 2, endColumn: 9 });
    session.reveal({ docId: 'x', line: 1, column: 1, endLine: 1, endColumn: 2 });
    expect(editor.revealedRanges).toEqual([
      { startLine: 4, startColumn: 7, endLine: 4, endColumn: 13 },
      { startLine: 2, startColumn: 1, endLine: 3, endColumn: Number.MAX_SAFE_INTEGER },
    ]);
    expect(editor.revealed).toEqual([{ line: 5, column: 2 }]);
  });

  it('view.setMode lays out the page for the open document only, and view.state reports the mode', () => {
    vi.useFakeTimers();
    try {
      const { session, sent, modes } = setup();
      session.setViewMode({ docId: 'd1', mode: 'split' }); // no document yet
      expect(modes).toEqual([]);
      session.open(openPayload);
      session.setViewMode({ docId: 'other', mode: 'split' });
      expect(modes).toEqual([]);
      expect(session.viewMode).toBe('raw');
      session.setViewMode({ docId: 'd1', mode: 'split' });
      session.setViewMode({ docId: 'd1', mode: 'split' }); // unchanged: no second layout pass
      expect(modes).toEqual(['split']);
      expect(session.viewMode).toBe('split');
      vi.advanceTimersByTime(60);
      const last = sent.filter((e) => e.type === 'view.state').at(-1);
      expect(last?.payload).toMatchObject({ docId: 'd1', state: { viewMode: 'split' } });
    } finally {
      vi.useRealTimers();
    }
  });
});

describe('EditorSession content zoom (folio-4x5.16, ADR 0734)', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  function setupZoom(): { editor: FakeEditor; session: EditorSession; sent: Sent[]; zooms: number[] } {
    const editor = new FakeEditor();
    const sent: Sent[] = [];
    const zooms: number[] = [];
    const session = new EditorSession(editor, {
      emit: (type, payload) => sent.push({ type, payload } as Sent),
      setRenderState: () => undefined,
      viewStateDelayMs: 50,
      onZoom: (zoom) => zooms.push(zoom),
    });
    return { editor, session, sent, zooms };
  }

  const zoomsSent = (sent: Sent[]): number[] => sent.flatMap((s) => (s.type === 'view.state' ? [s.payload.state.zoom] : []));

  it('reports the start zoom once, then every change, and the restored zoom of doc.open', () => {
    const { session, zooms } = setupZoom();
    expect(zooms).toEqual([1]);
    session.open({ ...openPayload, viewState: { cursor: { line: 1, column: 1 }, selections: [], firstVisibleLine: 1, scrollTop: 0, zoom: 2, viewMode: 'rendered' } });
    session.zoomBy('in');
    session.zoomBy('out');
    session.zoomBy('out');
    expect(zooms).toEqual([1, 2, 2.5, 2, 1.75]);
  });

  it('steps through the preset steps and scales the editor font', () => {
    const { editor, session } = setupZoom();
    session.open(openPayload);
    session.zoomBy('in');
    session.zoomBy('in');
    expect(session.zoom).toBe(1.25);
    expect(editor.options?.fontSize).toBe(17.5);
  });

  it('resets to editor.zoom from the settings', () => {
    const { session, zooms } = setupZoom();
    session.open(openPayload);
    session.setSettings({ ...DEFAULT_SETTINGS, defaultZoom: 1.5 });
    expect(session.defaultZoom).toBe(1.5);
    // The setting alone does not move this view: the host decides which tabs follow it (view.setZoom).
    expect(session.zoom).toBe(1);
    session.zoomBy('in');
    session.zoomBy('reset');
    expect(session.zoom).toBe(1.5);
    expect(zooms).toEqual([1, 1.1, 1.5]);
  });

  it('takes view.setZoom for the open document only, clamped, and reports it in view.state', () => {
    const { editor, session, sent, zooms } = setupZoom();
    session.open(openPayload);
    session.setZoom({ docId: 'other', zoom: 2 });
    expect(session.zoom).toBe(1);
    session.setZoom({ docId: 'd1', zoom: 2 });
    expect(session.zoom).toBe(2);
    expect(editor.options?.fontSize).toBe(28);
    session.setZoom({ docId: 'd1', zoom: 40 });
    expect(session.zoom).toBe(5);
    session.setZoom({ docId: 'd1', zoom: 5 });
    expect(zooms).toEqual([1, 2, 5]);
    vi.advanceTimersByTime(50);
    expect(zoomsSent(sent).at(-1)).toBe(5);
  });

  it('ignores view.setZoom before any document is open', () => {
    const { session, zooms } = setupZoom();
    session.setZoom({ docId: 'd1', zoom: 2 });
    expect(session.zoom).toBe(1);
    expect(zooms).toEqual([1]);
  });
});
