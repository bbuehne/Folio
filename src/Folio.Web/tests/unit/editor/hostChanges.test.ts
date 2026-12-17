// The session's side of the changed-region highlight and "What changed" (folio-e33.7, ADR 0352, 0355, 0356).
import { describe, expect, it } from 'vitest';
import type { DocOpenPayload, TextEdit } from '../../../src/bridge/protocol';
import type { LineRange } from '../../../src/editor/changedRegions';
import { EditorSession, type ReloadInfo } from '../../../src/editor/session';
import { FakeEditor } from './fakeEditor';

const open: DocOpenPayload = { docId: 'd1', displayName: 'a.md', languageId: 'markdown', newLineEol: 'lf', content: 'one\ntwo\nthree\nfour\nfive', version: 3, readOnly: false };

const edit = (startLine: number, startColumn: number, endLine: number, endColumn: number, text: string): TextEdit => ({ range: { startLine, startColumn, endLine, endColumn }, text });

function setup(): { editor: FakeEditor; session: EditorSession; log: string[]; reloads: ReloadInfo[]; highlighted: LineRange[][] } {
  const editor = new FakeEditor();
  const log: string[] = [];
  const reloads: ReloadInfo[] = [];
  const highlighted: LineRange[][] = [];
  const session = new EditorSession(editor, {
    emit: () => undefined,
    setRenderState: () => undefined,
    observer: {
      opened: () => undefined,
      changed: () => log.push('observer.changed'),
      languageChanged: () => undefined,
      marksChanged: (_doc, state) => {
        log.push('observer.marksChanged');
        highlighted.push([...state.fresh]);
      },
      closed: () => undefined,
    },
    hostChanges: {
      reloaded: (info) => {
        log.push('reloaded');
        reloads.push(info);
      },
      edited: (docId) => log.push(`edited ${docId}`),
      closed: () => log.push('closed'),
    },
  });
  return { editor, session, log, reloads, highlighted };
}

const apply = (session: EditorSession, baseVersion: number, edits: TextEdit[], reason: 'reload' | 'revert' | 'eolChange' | 'acceptHunk', highlight: boolean): void => {
  session.applyEdits({ docId: 'd1', baseVersion, edits, reason, highlight, keepScroll: false });
};

describe('EditorSession reload notifications', () => {
  it('tells the listener about a reload with highlight, with the text before it and the changed lines of the text after it', () => {
    const { session, reloads, highlighted, log } = setup();
    session.open(open);
    apply(session, 3, [edit(2, 1, 2, 4, 'TWO\nTWO AGAIN'), edit(5, 1, 5, 5, 'FIVE')], 'reload', true);
    expect(reloads).toEqual([
      {
        docId: 'd1',
        version: 4,
        previousText: 'one\ntwo\nthree\nfour\nfive',
        lineRanges: [
          { start: 2, end: 3 },
          { start: 6, end: 6 },
        ],
      },
    ]);
    expect(highlighted).toEqual([reloads[0]?.lineRanges]);
    // The preview hears about the version first, then the highlight, then What changed.
    expect(log).toEqual(['observer.changed', 'observer.marksChanged', 'reloaded']);
  });

  it('offers What changed only for reason reload with highlight; other highlighted reasons still mark the views, except revert, which clears them (ADR 0834)', () => {
    const { session, reloads, highlighted } = setup();
    session.open(open);
    apply(session, 3, [edit(1, 1, 1, 4, 'ONE')], 'reload', false);
    apply(session, 4, [edit(2, 1, 2, 4, 'TWO')], 'acceptHunk', true);
    apply(session, 5, [edit(3, 1, 3, 6, 'THREE')], 'acceptHunk', true);
    expect(reloads).toEqual([]);
    // Each write is reported as its own fresh runs (the second replaces the first, mode untilNextWrite).
    expect(highlighted).toEqual([[{ start: 2, end: 2 }], [{ start: 3, end: 3 }]]);
    apply(session, 6, [edit(1, 1, 1, 4, 'uno')], 'revert', true);
    expect(session.changeMarks.runs).toEqual([]);
  });

  it('does not read the previous text when no listener exists, and an empty batch is not a reload', () => {
    const editor = new FakeEditor();
    const session = new EditorSession(editor, { emit: () => undefined, setRenderState: () => undefined });
    session.open(open);
    expect(session.applyEdits({ docId: 'd1', baseVersion: 3, edits: [edit(1, 1, 1, 4, 'ONE')], reason: 'reload', highlight: true, keepScroll: false })).toEqual({ version: 4 });
    const { session: s2, reloads } = setup();
    s2.open(open);
    expect(s2.applyEdits({ docId: 'd1', baseVersion: 3, edits: [], reason: 'reload', highlight: true, keepScroll: false })).toEqual({ version: 3 });
    expect(reloads).toEqual([]);
  });

  it('reports edits that are not the host (typing, undo, redo), never the host echo', () => {
    const { editor, session, log } = setup();
    session.open(open);
    apply(session, 3, [edit(1, 1, 1, 4, 'ONE')], 'reload', false);
    expect(log.filter((l) => l.startsWith('edited'))).toEqual([]);
    editor.model?.userEdit([edit(2, 1, 2, 1, 'x')]);
    editor.model?.undo();
    expect(log.filter((l) => l.startsWith('edited'))).toEqual(['edited d1', 'edited d1']);
  });

  it('tells the listener when the document closes (another doc.open)', () => {
    const { session, log } = setup();
    session.open(open);
    session.open({ ...open, version: 9 });
    expect(log).toEqual(['closed']);
  });
});
