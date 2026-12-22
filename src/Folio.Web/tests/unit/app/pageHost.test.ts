import { describe, expect, it } from 'vitest';
import { BridgeClient } from '../../../src/bridge/client';
import type { DocOpenPayload, HelloResult } from '../../../src/bridge/protocol';
import { lfSha256 } from '../../../src/bridge/text';
import { TestTransport } from '../../../src/bridge/transport';
import { EditorSession } from '../../../src/editor/session';
import { bridgeEmitter, startPageHost, type DiffHandlers, type PageHostOptions } from '../../../src/host/pageHost';
import { readJson } from '../bridge/fixtures';
import { FakeEditor } from '../editor/fakeEditor';

type Sent = Record<string, unknown>;

// The golden with a user stylesheet (ADR 0271); the plain one is `bridge.hello.response.json`.
const helloResult = (readJson('valid/bridge.hello.response.custom-css.json') as { payload: HelloResult }).payload;

const openPayload: DocOpenPayload = {
  docId: 'd1',
  displayName: 'a.md',
  languageId: 'markdown',
  newLineEol: 'crlf',
  content: '# Title\r\nline\r\n',
  version: 7,
  readOnly: false,
};

async function connected(diff?: DiffHandlers, extra: Pick<PageHostOptions, 'onToggleOutline' | 'regions'> = {}): Promise<{ transport: TestTransport; editor: FakeEditor; session: EditorSession; shortcuts: unknown[]; actions: unknown[]; css: string[] }> {
  const transport = new TestTransport();
  const client = new BridgeClient(transport, { buildId: 'b', onDiagnostic: () => undefined });
  const editor = new FakeEditor();
  const session = new EditorSession(editor, { emit: bridgeEmitter(client), setRenderState: () => undefined });
  const shortcuts: unknown[] = [];
  const actions: unknown[] = [];
  const css: string[] = [];
  const started = startPageHost(client, session, {
    ...(diff === undefined ? {} : { diff }),
    onShortcuts: (s) => shortcuts.push(...s),
    onEditorAction: (a) => actions.push(a),
    onCustomCss: (text) => css.push(text),
    ...extra,
  });
  const hello = await transport.next((m) => m['type'] === 'bridge.hello');
  transport.deliver({ v: 1, id: 'h-1', kind: 'response', type: 'bridge.hello', correlationId: hello['id'], payload: helloResult });
  // ADR 0092: the host may send doc.open right behind its hello reply.
  transport.deliver({ v: 1, id: 'h-2', kind: 'request', type: 'doc.open', payload: openPayload });
  await started;
  await transport.next((m) => m['kind'] === 'response' && m['correlationId'] === 'h-2');
  return { transport, editor, session, shortcuts, actions, css };
}

function request(transport: TestTransport, id: string, type: string, payload: unknown): Promise<Sent> {
  transport.deliver({ v: 1, id, kind: 'request', type, payload });
  return transport.next((m) => m['kind'] === 'response' && m['correlationId'] === id);
}

describe('page host', () => {
  it('answers a doc.open that arrives right behind the hello reply', async () => {
    const { transport, editor } = await connected();
    const reply = transport.sent.find((m) => m['correlationId'] === 'h-2');
    expect(reply?.['payload']).toEqual({ version: 7 });
    expect(editor.model?.getText()).toBe(openPayload.content);
  });

  it('applies the hello theme, settings and forwarded shortcuts', async () => {
    const { editor, shortcuts } = await connected();
    expect(editor.theme).toEqual(helloResult.theme);
    expect(editor.options).toMatchObject({ wordWrap: helloResult.settings.wordWrap, minimap: helloResult.settings.minimap, fontFamily: helloResult.settings.fontFamily });
    expect(shortcuts).toEqual(helloResult.forwardedShortcuts);
  });

  it('sends doc.changed for a model edit, before the doc.flush reply that follows it', async () => {
    const { transport, editor } = await connected();
    editor.model?.userEdit([{ range: { startLine: 2, startColumn: 5, endLine: 2, endColumn: 5 }, text: '!' }]);
    const flush = await request(transport, 'h-3', 'doc.flush', { docId: 'd1' });
    expect(flush['payload']).toEqual({ version: 8, ...(await lfSha256('# Title\nline!\n')) });
    const changedIndex = transport.sent.findIndex((m) => m['type'] === 'doc.changed');
    expect(changedIndex).toBeGreaterThanOrEqual(0);
    expect(changedIndex).toBeLessThan(transport.sent.indexOf(flush));
    expect(transport.sent[changedIndex]?.['payload']).toMatchObject({ docId: 'd1', baseVersion: 7, version: 8, origin: 'user' });
  });

  it('answers doc.getText and maps a conflict to the bridge error with currentVersion', async () => {
    const { transport, editor } = await connected();
    const text = await request(transport, 'h-3', 'doc.getText', { docId: 'd1' });
    expect(text['payload']).toEqual({ version: 7, content: openPayload.content });
    editor.model?.userEdit([{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: 'x' }]);
    const reply = await request(transport, 'h-4', 'doc.applyEdits', { docId: 'd1', baseVersion: 7, edits: [], reason: 'reload', highlight: false, keepScroll: false });
    expect(reply['error']).toMatchObject({ code: 'conflict', details: { currentVersion: 8 } });
  });

  it('answers not_found for a document that is not open', async () => {
    const { transport } = await connected();
    const reply = await request(transport, 'h-3', 'doc.getText', { docId: 'nope' });
    expect((reply['error'] as { code: string }).code).toBe('not_found');
  });

  it('routes theme.changed, settings.changed, doc.setOptions and view.reveal', async () => {
    const { transport, editor } = await connected();
    transport.deliver({ v: 1, id: 'h-3', kind: 'event', type: 'theme.changed', payload: { mode: 'dark', accent: '#112233', reducedMotion: false } });
    transport.deliver({ v: 1, id: 'h-4', kind: 'event', type: 'settings.changed', payload: { ...helloResult.settings, fontSize: 18 } });
    transport.deliver({ v: 1, id: 'h-5', kind: 'event', type: 'doc.setOptions', payload: { docId: 'd1', readOnly: true } });
    transport.deliver({ v: 1, id: 'h-6', kind: 'event', type: 'view.reveal', payload: { docId: 'd1', line: 2, column: 3 } });
    expect(editor.theme?.mode).toBe('dark');
    expect(editor.options).toMatchObject({ fontSize: 18, readOnly: true });
    expect(editor.revealed).toEqual([{ line: 2, column: 3 }]);
  });

  it('routes view.setMode to the session', async () => {
    const { transport, session } = await connected();
    transport.deliver({ v: 1, id: 'h-7', kind: 'event', type: 'view.setMode', payload: { docId: 'd1', mode: 'rendered' } });
    expect(session.viewMode).toBe('rendered');
  });

  it('hands view.toggleOutline events to the page (folio-y2u.7)', async () => {
    const toggles: unknown[] = [];
    const { transport } = await connected(undefined, { onToggleOutline: (p) => toggles.push(p) });
    transport.deliver({ v: 1, id: 'h-9', kind: 'event', type: 'view.toggleOutline', payload: { docId: 'd1' } });
    transport.deliver({ v: 1, id: 'h-10', kind: 'event', type: 'view.toggleOutline', payload: { docId: 'd1', open: true } });
    expect(toggles).toEqual([{ docId: 'd1' }, { docId: 'd1', open: true }]);
  });

  it('answers view.regions and hands view.focusRegion to the page (folio-1nw)', async () => {
    const focused: unknown[] = [];
    const { transport } = await connected(undefined, {
      regions: {
        answer: ({ docId }) => (docId === 'd1' ? { regions: ['editor', 'preview'], focused: 'preview' } : { regions: [] }),
        focus: (payload) => focused.push(payload),
      },
    });
    const reply = await request(transport, 'h-11', 'view.regions', { docId: 'd1' });
    expect(reply['payload']).toEqual({ regions: ['editor', 'preview'], focused: 'preview' });
    transport.deliver({ v: 1, id: 'h-12', kind: 'event', type: 'view.focusRegion', payload: { docId: 'd1', region: 'outline' } });
    expect(focused).toEqual([{ docId: 'd1', region: 'outline' }]);
  });

  it('hands editor.action events to the page', async () => {
    const { transport, actions } = await connected();
    transport.deliver({ v: 1, id: 'h-8', kind: 'event', type: 'editor.action', payload: { docId: 'd1', action: 'formatTable' } });
    expect(actions).toEqual([{ docId: 'd1', action: 'formatTable' }]);
  });

  it('hands diff.open to the page and answers with its result, and diff.close as an event', async () => {
    const opened: unknown[] = [];
    const closed: unknown[] = [];
    const { transport } = await connected({
      open: (payload) => {
        opened.push(payload);
        return { version: 7 };
      },
      close: (payload) => {
        closed.push(payload);
      },
    });
    const reply = await request(transport, 'h-20', 'diff.open', { docId: 'd1', diskText: 'a b', diskLabel: 'On disk' });
    expect(reply['payload']).toEqual({ version: 7 });
    expect(opened).toEqual([{ docId: 'd1', diskText: 'a b', diskLabel: 'On disk' }]);
    transport.deliver({ v: 1, id: 'h-21', kind: 'event', type: 'diff.close', payload: { docId: 'd1' } });
    expect(closed).toEqual([{ docId: 'd1' }]);
  });

  it('refuses diff.open when the page has no diff view registered', async () => {
    const { transport } = await connected();
    const reply = await request(transport, 'h-22', 'diff.open', { docId: 'd1', diskText: 'x' });
    expect(reply['error']).toBeDefined();
  });

  it('hands the user stylesheet from bridge.hello to the page, then every theme.customCss', async () => {
    const { transport, css } = await connected();
    expect(css).toEqual([helloResult.customCss]);
    expect(helloResult.customCss).toBeTruthy();
    transport.deliver({ v: 1, id: 'h-9', kind: 'event', type: 'theme.customCss', payload: { css: 'h1 { color: red }' } });
    transport.deliver({ v: 1, id: 'h-10', kind: 'event', type: 'theme.customCss', payload: { css: '' } });
    expect(css.slice(1)).toEqual(['h1 { color: red }', '']);
  });

  it('hands the shortcuts from bridge.hello to the page, then every whole table of shortcuts.changed (ADR 0866)', async () => {
    const { transport, shortcuts } = await connected();
    expect(shortcuts).toEqual(helloResult.forwardedShortcuts);
    const changed = [{ chord: 'Ctrl+Alt+KeyK', commandId: 'file.save' }];
    transport.deliver({ v: 1, id: 'h-9', kind: 'event', type: 'shortcuts.changed', payload: { forwardedShortcuts: changed } });
    expect(shortcuts.slice(helloResult.forwardedShortcuts.length)).toEqual(changed);
  });

  it('does not put the table of bridge.hello over a newer one that arrived right behind it', async () => {
    const transport = new TestTransport();
    const client = new BridgeClient(transport, { buildId: 'b', onDiagnostic: () => undefined });
    const session = new EditorSession(new FakeEditor(), { emit: bridgeEmitter(client), setRenderState: () => undefined });
    const tables: unknown[] = [];
    const started = startPageHost(client, session, { onShortcuts: (s) => tables.push(s) });
    const hello = await transport.next((m) => m['type'] === 'bridge.hello');
    transport.deliver({ v: 1, id: 'h-1', kind: 'response', type: 'bridge.hello', correlationId: hello['id'], payload: helloResult });
    transport.deliver({ v: 1, id: 'h-2', kind: 'event', type: 'shortcuts.changed', payload: { forwardedShortcuts: [] } });
    await started;
    expect(tables).toEqual([[]]);
  });

  it('a later doc.open replaces the model (reload or crash recovery)', async () => {
    const { transport, editor } = await connected();
    await request(transport, 'h-3', 'doc.open', { ...openPayload, content: 'new', version: 9 });
    expect(editor.model?.getText()).toBe('new');
    expect(editor.models[0]?.disposed).toBe(true);
  });
});
