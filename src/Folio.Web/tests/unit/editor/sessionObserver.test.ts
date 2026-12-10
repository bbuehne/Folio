// The editor session's document observer, which drives the live preview (folio-7aq.14).
import { describe, expect, it } from 'vitest';
import type { DocOpenPayload } from '../../../src/bridge/protocol';
import { EditorSession, type ObservedDocument } from '../../../src/editor/session';
import { FakeEditor } from './fakeEditor';

const open: DocOpenPayload = { docId: 'd1', displayName: 'a.md', languageId: 'markdown', newLineEol: 'lf', content: 'one\ntwo', version: 3, readOnly: false };

function setup(): { editor: FakeEditor; session: EditorSession; log: string[]; docs: ObservedDocument[] } {
  const editor = new FakeEditor();
  const log: string[] = [];
  const docs: ObservedDocument[] = [];
  const session = new EditorSession(editor, {
    emit: () => undefined,
    setRenderState: (state, seq) => log.push(`state ${state} ${String(seq)}`),
    observer: {
      opened: (d) => {
        log.push(`opened ${d.docId} seq ${String(d.seq)} v${String(d.version)}`);
        docs.push(d);
      },
      changed: (d) => {
        log.push(`changed v${String(d.version)}`);
        docs.push(d);
      },
      languageChanged: (d) => log.push(`language ${d.languageId}`),
      readOnlyChanged: (d) => log.push(`readOnly ${String(d.readOnly)}`),
      closed: () => log.push('closed'),
    },
  });
  return { editor, session, log, docs };
}

describe('EditorSession observer', () => {
  it('reports open after the render state went pending, then every forwarded change with the new version', () => {
    const { editor, session, log, docs } = setup();
    session.open(open);
    editor.model?.userEdit([{ range: { startLine: 1, startColumn: 4, endLine: 1, endColumn: 4 }, text: '!' }]);
    expect(log).toEqual(['state pending 1', 'opened d1 seq 1 v3', 'changed v4']);
    expect(docs.at(-1)?.getText()).toBe('one!\ntwo');
  });

  it('reports host edits too, and a reopen as closed then opened with the next seq', () => {
    const { session, log } = setup();
    session.open(open);
    session.applyEdits({ docId: 'd1', baseVersion: 3, edits: [{ range: { startLine: 2, startColumn: 1, endLine: 2, endColumn: 1 }, text: 'x' }], reason: 'revert', highlight: false, keepScroll: false });
    session.open({ ...open, version: 9 });
    expect(log).toEqual(['state pending 1', 'opened d1 seq 1 v3', 'changed v4', 'state pending 2', 'closed', 'opened d1 seq 2 v9']);
  });

  it('reports a language change from doc.setOptions once', () => {
    const { session, log } = setup();
    session.open(open);
    session.setOptions({ docId: 'd1', languageId: 'plaintext' });
    session.setOptions({ docId: 'd1', languageId: 'plaintext' });
    expect(log.filter((l) => l.startsWith('language'))).toEqual(['language plaintext']);
  });

  it('carries the read-only state and reports each change of it once (task checkboxes follow it)', () => {
    const { session, log, docs } = setup();
    session.open(open);
    expect(docs.at(-1)?.readOnly).toBe(false);
    session.setOptions({ docId: 'd1', readOnly: true });
    session.setOptions({ docId: 'd1', readOnly: true });
    session.setOptions({ docId: 'd1', readOnly: false });
    expect(log.filter((l) => l.startsWith('readOnly'))).toEqual(['readOnly true', 'readOnly false']);
    expect(docs.at(-1)?.readOnly).toBe(false);
  });
});
