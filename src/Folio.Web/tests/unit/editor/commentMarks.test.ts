// Review comments in the editor session (folio-d64.6.2, ADR 0869): which passage a selection is, which marks are taken, how they
// follow the text, and what is sent when one is activated.
import { describe, expect, it } from 'vitest';
import type { CommentMark, DocOpenPayload, EolKind, Selection, TextRange } from '../../../src/bridge/protocol';
import { describeMarks, MAX_COMMENT_MARKS } from '../../../src/editor/commentMarks';
import { EditorSession } from '../../../src/editor/session';
import { FakeEditor } from './fakeEditor';

const TEXT = ['# Title', '', 'a 😀 word', 'last line', '   ', 'end'].join('\n');
const range = (startLine: number, startColumn: number, endLine: number, endColumn: number): TextRange => ({ startLine, startColumn, endLine, endColumn });
const select = (al: number, ac: number, bl: number, bc: number): Selection => ({ anchor: { line: al, column: ac }, active: { line: bl, column: bc } });
const mark = (id: string, r: TextRange, over: Partial<CommentMark> = {}): CommentMark => ({ id, range: r, kind: 'found', uncertain: false, ...over });

function setup(content = TEXT, eol: EolKind = 'lf'): { editor: FakeEditor; session: EditorSession; sent: { type: string; payload: unknown }[]; seen: { version: number; ids: string[]; lines: number[] }[] } {
  const editor = new FakeEditor();
  const sent: { type: string; payload: unknown }[] = [];
  const seen: { version: number; ids: string[]; lines: number[] }[] = [];
  const session = new EditorSession(editor, {
    emit: (type, payload) => sent.push({ type, payload }),
    setRenderState: () => undefined,
    observer: {
      opened: () => undefined,
      changed: () => undefined,
      languageChanged: () => undefined,
      closed: () => undefined,
      commentMarksChanged: (doc, marks) => seen.push({ version: doc.version, ids: marks.map((m) => m.id), lines: marks.map((m) => m.range.startLine) }),
    },
  });
  const open: DocOpenPayload = { docId: 'd1', displayName: 'a.md', languageId: 'markdown', newLineEol: eol, content, version: 5, readOnly: false };
  session.open(open);
  return { editor, session, sent, seen };
}

function passage(selection: Selection | undefined, content = TEXT, eol: EolKind = 'lf'): unknown {
  const { editor, session } = setup(content, eol);
  editor.snapshot = { selections: selection === undefined ? [] : [selection], firstVisibleLine: 1, scrollTop: 0 };
  return session.selectedPassage('d1');
}

describe('the passage of the editor selection', () => {
  it('is the exact selection with the version of the text, also when it was made backwards', () => {
    expect(passage(select(3, 1, 4, 5))).toEqual({ version: 5, passage: { range: range(3, 1, 4, 5) } });
    expect(passage(select(4, 5, 3, 1))).toEqual({ version: 5, passage: { range: range(3, 1, 4, 5) } });
    expect(passage(select(3, 8, 3, 6))).toEqual({ version: 5, passage: { range: range(3, 6, 3, 8) } });
  });

  it('keeps an end at column 1 of the next line, and counts an emoji as two columns', () => {
    expect(passage(select(3, 1, 4, 1))).toEqual({ version: 5, passage: { range: range(3, 1, 4, 1) } });
    expect(passage(select(3, 6, 3, 10))).toEqual({ version: 5, passage: { range: range(3, 6, 3, 10) } });
  });

  it('is the whole line of the caret without its break when nothing is selected, in a CRLF document too', () => {
    expect(passage(select(3, 4, 3, 4))).toEqual({ version: 5, passage: { range: range(3, 1, 3, 'a 😀 word'.length + 1) } });
    expect(passage(select(4, 1, 4, 1), TEXT.replaceAll('\n', '\r\n'), 'crlf')).toEqual({ version: 5, passage: { range: range(4, 1, 4, 10) } });
    expect(passage(undefined)).toEqual({ version: 5, passage: { range: range(1, 1, 1, 8) } });
  });

  it('is none on an empty line and on a line of white space', () => {
    expect(passage(select(2, 1, 2, 1))).toEqual({ version: 5, passage: { none: 'emptyLine' } });
    expect(passage(select(5, 3, 5, 3))).toEqual({ version: 5, passage: { none: 'emptyLine' } });
  });

  it('of whole lines leaves blank lines at both ends out', () => {
    const { session } = setup();
    expect(session.linePassage('d1', 2, 5)).toEqual({ range: range(3, 1, 4, 10) });
    expect(session.linePassage('d1', 5, 99)).toEqual({ range: range(6, 1, 6, 4) });
  });

  it('is refused for a document that is not open', () => {
    const { session } = setup();
    expect(() => session.selectedPassage('other')).toThrow(/not open/);
  });
});

describe('comment marks in the session', () => {
  const send = (session: EditorSession, marks: CommentMark[], version = 5, docId = 'd1'): void => {
    session.setCommentMarks({ docId, version, marks });
  };

  it('draws a set in document order in both views, and replaces it', () => {
    const { editor, session, seen } = setup();
    send(session, [mark('b', range(4, 1, 4, 5)), mark('a', range(1, 1, 1, 3), { kind: 'changed', uncertain: true })]);
    expect(editor.commentsDrawn.at(-1)?.map((m) => m.id)).toEqual(['a', 'b']);
    expect(seen).toEqual([{ version: 5, ids: ['a', 'b'], lines: [1, 4] }]);
    send(session, [mark('c', range(3, 1, 3, 2))]);
    expect(session.commentMarks.map((m) => m.id)).toEqual(['c']);
  });

  it('ignores a set for another version or document, but always takes an empty one', () => {
    const { session } = setup();
    send(session, [mark('a', range(1, 1, 1, 3))]);
    send(session, [mark('b', range(1, 1, 1, 3))], 4);
    send(session, [mark('b', range(1, 1, 1, 3))], 5, 'other');
    send(session, [], 5, 'other');
    expect(session.commentMarks.map((m) => m.id)).toEqual(['a']);
    send(session, [], 1);
    expect(session.commentMarks).toEqual([]);
  });

  it('takes only ranges inside the text, each id once, and at most 200', () => {
    const { session } = setup();
    send(session, [
      mark('ok', range(1, 1, 1, 8)),
      mark('ok', range(3, 1, 3, 2)),
      mark('', range(1, 1, 1, 2)),
      mark('x'.repeat(65), range(1, 1, 1, 2)),
      mark('line', range(1, 1, 99, 1)),
      mark('column', range(1, 1, 1, 9)),
      mark('zero', range(0, 1, 1, 1)),
      mark('fraction', range(1, 1.5, 1, 2)),
      mark('backwards', range(3, 4, 3, 2)),
      mark('empty', range(3, 1, 3, 1)),
    ]);
    expect(session.commentMarks.map((m) => m.id)).toEqual(['ok', 'empty']);
    send(session, Array.from({ length: 300 }, (_, i) => mark(`m${String(i)}`, range(1, 1, 1, 2))));
    expect(session.commentMarks).toHaveLength(MAX_COMMENT_MARKS);
  });

  it('moves with an edit: the preview hears the new places after the change, with the new version', () => {
    const { editor, session, seen } = setup();
    send(session, [mark('a', range(4, 1, 4, 5))]);
    editor.movedComments = [range(5, 1, 5, 5)]; // what Monaco's decorations say after the edit below
    editor.model?.userEdit([{ range: range(1, 1, 1, 1), text: 'new\n' }]);
    expect(seen.at(-1)).toEqual({ version: 6, ids: ['a'], lines: [5] });
    expect(session.commentMarks[0]?.range).toEqual(range(5, 1, 5, 5));
  });

  it('tells the host which comments were activated, in document order, and only known ones', () => {
    const { editor, session, sent } = setup();
    editor.clickCommentMark('a');
    expect(sent.filter((s) => s.type === 'comments.activated')).toEqual([]);
    send(session, [mark('b', range(4, 1, 4, 5)), mark('a', range(4, 2, 4, 5))]);
    editor.clickCommentMark('a', 'gone', 'b');
    session.activateComments(['gone']);
    expect(sent.filter((s) => s.type === 'comments.activated')).toEqual([{ type: 'comments.activated', payload: { docId: 'd1', ids: ['b', 'a'] } }]);
  });

  it('forgets the marks with the document', () => {
    const { session } = setup();
    send(session, [mark('a', range(1, 1, 1, 3))]);
    session.open({ docId: 'd2', displayName: 'b.md', languageId: 'markdown', newLineEol: 'lf', content: 'x', version: 5, readOnly: false });
    expect(session.commentMarks).toEqual([]);
  });
});

describe('describeMarks', () => {
  it('says how many, which text changed and which place is a guess', () => {
    const m = (kind: 'found' | 'changed', uncertain = false): { kind: 'found' | 'changed'; uncertain: boolean } => ({ kind, uncertain });
    expect(describeMarks([m('found')])).toBe('Comment');
    expect(describeMarks([m('changed', true)])).toBe('Comment, text changed, place not certain');
    expect(describeMarks([m('found'), m('changed'), m('found', true)])).toBe('3 comments, 1 on changed text, 1 place not certain');
  });
});
