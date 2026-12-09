import { describe, expect, it } from 'vitest';
import { BridgeClient } from '../../../src/bridge/client';
import type { DocOpenPayload, HelloResult } from '../../../src/bridge/protocol';
import { lfSha256 } from '../../../src/bridge/text';
import { TestTransport } from '../../../src/bridge/transport';
import { PlainTextDocument, startPageHost } from '../../../src/host/pageHost';
import { readJson } from '../bridge/fixtures';

type Sent = Record<string, unknown>;

const helloResult = (readJson('valid/bridge.hello.response.json') as { payload: HelloResult }).payload;

const openPayload: DocOpenPayload = {
  docId: 'd1',
  displayName: 'a.md',
  languageId: 'markdown',
  newLineEol: 'crlf',
  content: '# Title\r\nline\r\n',
  version: 7,
  readOnly: false,
};

async function connected(): Promise<{ transport: TestTransport; doc: PlainTextDocument }> {
  const transport = new TestTransport();
  const client = new BridgeClient(transport, { buildId: 'b', onDiagnostic: () => undefined });
  const doc = new PlainTextDocument();
  const started = startPageHost(client, doc);
  const hello = await transport.next((m) => m['type'] === 'bridge.hello');
  transport.deliver({ v: 1, id: 'h-1', kind: 'response', type: 'bridge.hello', correlationId: hello['id'], payload: helloResult });
  await started;
  return { transport, doc };
}

function request(transport: TestTransport, id: string, type: string, payload: unknown): Promise<Sent> {
  transport.deliver({ v: 1, id, kind: 'request', type, payload });
  return transport.next((m) => m['kind'] === 'response' && m['correlationId'] === id);
}

describe('page host', () => {
  it('registers handlers before the handshake so doc.open right behind hello is answered', async () => {
    const { transport, doc } = await connected();
    const reply = await request(transport, 'h-2', 'doc.open', openPayload);
    expect(reply['payload']).toEqual({ version: 7 });
    expect(doc.current?.content).toBe(openPayload.content);
  });

  it('answers doc.getText and doc.flush from the opened text', async () => {
    const { transport } = await connected();
    await request(transport, 'h-2', 'doc.open', openPayload);
    const text = await request(transport, 'h-3', 'doc.getText', { docId: 'd1' });
    expect(text['payload']).toEqual({ version: 7, content: openPayload.content });
    const flush = await request(transport, 'h-4', 'doc.flush', { docId: 'd1' });
    expect(flush['payload']).toEqual({ version: 7, ...(await lfSha256(openPayload.content)) });
  });

  it('answers not_found for a document that is not open', async () => {
    const { transport } = await connected();
    const reply = await request(transport, 'h-2', 'doc.getText', { docId: 'nope' });
    expect((reply['error'] as { code: string }).code).toBe('not_found');
  });

  it('a later doc.open replaces the text (reload or crash recovery)', async () => {
    const { transport, doc } = await connected();
    await request(transport, 'h-2', 'doc.open', openPayload);
    await request(transport, 'h-3', 'doc.open', { ...openPayload, content: 'new', version: 9 });
    expect(doc.current).toMatchObject({ content: 'new', version: 9 });
  });
});
