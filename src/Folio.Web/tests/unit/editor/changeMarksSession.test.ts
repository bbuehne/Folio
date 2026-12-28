// The session's side of the lasting change marks (folio-d64.2.1, ADR 0834): modes from the settings, the count event, F8 in the
// raw view, Escape/clear, and when the marks are dropped.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ChangeMarksMode, DocOpenPayload, TextEdit } from '../../../src/bridge/protocol';
import type { MarksState } from '../../../src/editor/changeMarks';
import { DEFAULT_SETTINGS, EditorSession, type SessionEvents } from '../../../src/editor/session';
import { FakeEditor } from './fakeEditor';

const TEXT = ['one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight'].join('\n');
const open = (languageId = 'markdown'): DocOpenPayload => ({ docId: 'd1', displayName: 'a.md', languageId, newLineEol: 'lf', content: TEXT, version: 1, readOnly: false });
const edit = (startLine: number, startColumn: number, endLine: number, endColumn: number, text: string): TextEdit => ({ range: { startLine, startColumn, endLine, endColumn }, text });

function setup(mode?: ChangeMarksMode): { editor: FakeEditor; session: EditorSession; counts: number[]; written: number[]; states: MarksState[] } {
  const editor = new FakeEditor();
  const counts: number[] = [];
  const written: number[] = [];
  const states: MarksState[] = [];
  const session = new EditorSession(editor, {
    emit: (type, payload) => {
      if (type === 'changeMarks.count') counts.push((payload as SessionEvents['changeMarks.count']).count);
    },
    setRenderState: () => undefined,
    onChangeMarksWritten: (n) => written.push(n),
    observer: { opened: () => undefined, changed: () => undefined, languageChanged: () => undefined, marksChanged: (_d, s) => states.push(s), closed: () => undefined },
  });
  if (mode !== undefined) session.setSettings({ ...DEFAULT_SETTINGS, changeMarks: mode });
  return { editor, session, counts, written, states };
}

let version = 1;
const write = (session: EditorSession, edits: TextEdit[], reason: 'reload' | 'revert' = 'reload', highlight = true): void => {
  session.applyEdits({ docId: 'd1', baseVersion: version, edits, reason, highlight, keepScroll: false });
  version++;
};

beforeEach(() => {
  vi.useFakeTimers();
  version = 1;
});
afterEach(() => {
  vi.useRealTimers();
});

describe('change marks in the session', () => {
  it('an outside write marks its lines in the raw view (fresh first, steady after 1.8 s), sends the count once and announces once', () => {
    const { editor, session, counts, written } = setup();
    session.open(open());
    write(session, [edit(2, 1, 2, 4, 'TWO'), edit(5, 1, 5, 5, 'FIVE')]);
    expect(editor.marksDrawn.at(-1)).toEqual({
      runs: [{ start: 2, end: 2 }, { start: 5, end: 5 }],
      fresh: [{ start: 2, end: 2 }, { start: 5, end: 5 }],
      fade: false,
    });
    expect(counts).toEqual([2]);
    expect(written).toEqual([2]);
    vi.advanceTimersByTime(1900);
    expect(editor.marksDrawn.at(-1)?.fresh).toEqual([]);
    expect(editor.marksDrawn.at(-1)?.runs).toHaveLength(2);
    expect(counts).toEqual([2]); // the count did not change
  });

  it('untilNextWrite replaces the marks of the previous write; untilCleared adds them up and maps them', () => {
    const next = setup('untilNextWrite');
    next.session.open(open());
    write(next.session, [edit(2, 1, 2, 4, 'TWO')]);
    write(next.session, [edit(6, 1, 6, 4, 'SIX')]);
    expect(next.session.changeMarks.runs).toEqual([{ start: 6, end: 6 }]);

    version = 1;
    const kept = setup('untilCleared');
    kept.session.open(open());
    write(kept.session, [edit(2, 1, 2, 4, 'TWO')]);
    write(kept.session, [edit(1, 1, 1, 1, 'zero\n'), edit(6, 1, 6, 4, 'SIX')]);
    // The inserted line 1 and 'SIX' (now line 7) are the new write; 'TWO' moved down one line.
    expect(kept.session.changeMarks.runs).toEqual([{ start: 1, end: 1 }, { start: 3, end: 3 }, { start: 7, end: 7 }]);
    expect(kept.counts).toEqual([1, 3]);
    expect(kept.written).toEqual([1, 2]);
  });

  it('fade draws the flash alone, counts nothing and settles to no marks', () => {
    const { editor, session, counts, written } = setup('fade');
    session.open(open());
    write(session, [edit(2, 1, 2, 4, 'TWO')]);
    expect(editor.marksDrawn.at(-1)).toMatchObject({ fade: true, runs: [{ start: 2, end: 2 }] });
    expect(counts).toEqual([]);
    expect(written).toEqual([1]);
    vi.advanceTimersByTime(1900);
    expect(session.changeMarks.runs).toEqual([]);
  });

  it('F8 goes to the next marked line, Shift+F8 to the previous, wrapping', () => {
    const { editor, session } = setup();
    session.open(open());
    write(session, [edit(2, 1, 2, 4, 'TWO'), edit(5, 1, 5, 5, 'FIVE'), edit(7, 1, 7, 6, 'SEVEN')]);
    const at = (line: number): void => {
      editor.snapshot = { selections: [{ anchor: { line, column: 1 }, active: { line, column: 1 } }], firstVisibleLine: 1, scrollTop: 0 };
    };
    at(1);
    expect(session.goToChangeMark(1)).toBe(true);
    at(2);
    session.goToChangeMark(1);
    at(5);
    session.goToChangeMark(1);
    at(7);
    session.goToChangeMark(1); // wraps
    at(2);
    session.goToChangeMark(-1); // wraps back
    at(7);
    session.goToChangeMark(-1);
    expect(editor.markReveals).toEqual([2, 5, 7, 2, 7, 5]);
    expect(editor.markJumps).toEqual(Array.from({ length: 6 }, () => false));

    session.goToChangeMark(1, true); // follow mode: the first one, and at once
    expect(editor.markReveals.at(-1)).toBe(2);
    expect(editor.markJumps.at(-1)).toBe(true);
  });

  it('F8 does nothing without marks, and after the user typed (the raw marks are gone)', () => {
    const { editor, session } = setup();
    session.open(open());
    expect(session.goToChangeMark(1)).toBe(false);
    write(session, [edit(2, 1, 2, 4, 'TWO'), edit(5, 1, 5, 5, 'FIVE')]);
    editor.models[0]?.userEdit([edit(8, 1, 8, 1, 'x')]);
    expect(editor.marksDrawn.at(-1)).toMatchObject({ runs: [] });
    expect(session.goToChangeMark(1)).toBe(false);
    // The rendered view still has the marks of lines the user did not touch.
    expect(session.changeMarks.runs).toEqual([{ start: 2, end: 2 }, { start: 5, end: 5 }]);
    expect(session.changeMarkCount).toBe(2);
  });

  it('typing on a marked line drops that mark and updates the count; lines above move the others', () => {
    const { editor, session, counts } = setup();
    session.open(open());
    write(session, [edit(2, 1, 2, 4, 'TWO'), edit(5, 1, 5, 5, 'FIVE')]);
    editor.models[0]?.userEdit([edit(2, 2, 2, 2, 'x')]);
    expect(session.changeMarks.runs).toEqual([{ start: 5, end: 5 }]);
    editor.models[0]?.userEdit([edit(1, 1, 1, 1, 'new\n')]);
    expect(session.changeMarks.runs).toEqual([{ start: 6, end: 6 }]);
    expect(counts).toEqual([2, 1]);
  });

  it('clearChangeMarks removes every mark and reports 0', () => {
    const { editor, session, counts } = setup();
    session.open(open());
    expect(session.clearChangeMarks()).toBe(false);
    write(session, [edit(2, 1, 2, 4, 'TWO')]);
    expect(session.clearChangeMarks()).toBe(true);
    expect(editor.marksDrawn.at(-1)).toMatchObject({ runs: [] });
    expect(counts).toEqual([1, 0]);
  });

  it('Revert drops the marks; a write without highlight only moves them; doc.open drops them', () => {
    const { session, counts } = setup();
    session.open(open());
    write(session, [edit(2, 1, 2, 4, 'TWO')]);
    write(session, [edit(1, 1, 1, 1, 'a\n')], 'reload', false);
    expect(session.changeMarks.runs).toEqual([{ start: 3, end: 3 }]);
    write(session, [edit(3, 1, 3, 4, 'two')], 'revert', true);
    expect(session.changeMarks.runs).toEqual([]);
    expect(counts).toEqual([1, 0]);

    version = 1;
    session.open(open());
    write(session, [edit(2, 1, 2, 4, 'TWO')]);
    session.open(open()); // a new doc.open
    expect(session.changeMarks.runs).toEqual([]);
    expect(counts.at(-1)).toBe(0);
  });

  it('typing in a document with no rendered view clears the marks', () => {
    const { editor, session, counts } = setup();
    session.open(open('plaintext'));
    write(session, [edit(2, 1, 2, 4, 'TWO')]);
    editor.models[0]?.userEdit([edit(8, 1, 8, 1, 'x')]);
    expect(session.changeMarks.runs).toEqual([]);
    expect(counts).toEqual([1, 0]);
  });

  it('the observer (the preview) hears every change of the marks', () => {
    const { session, states } = setup();
    session.open(open());
    write(session, [edit(2, 1, 2, 4, 'TWO')]);
    expect(states.at(-1)?.runs).toEqual([{ start: 2, end: 2 }]);
    session.clearChangeMarks();
    expect(states.at(-1)?.runs).toEqual([]);
  });
});
