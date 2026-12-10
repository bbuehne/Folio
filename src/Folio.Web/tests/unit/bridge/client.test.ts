import { afterEach, describe, expect, it, vi } from 'vitest';
import { BridgeClient, BridgeRequestError, type DiagnosticLevel } from '../../../src/bridge/client';
import type { DocOpenPayload, Envelope, HelloResult, TransferChunk, TransferRef } from '../../../src/bridge/protocol';
import { lfSha256, utf8Length } from '../../../src/bridge/text';
import { splitPayload, TransferAssembler } from '../../../src/bridge/transfer';
import { TestTransport } from '../../../src/bridge/transport';
import { readJson } from './fixtures';

type Sent = Record<string, unknown>;

const helloResult = (readJson('valid/bridge.hello.response.json') as { payload: HelloResult }).payload;

interface Setup {
  transport: TestTransport;
  client: BridgeClient;
  diagnostics: [DiagnosticLevel, string][];
}

function setup(options: { maxMessageBytes?: number; chunkChars?: number } = {}): Setup {
  const transport = new TestTransport();
  const diagnostics: [DiagnosticLevel, string][] = [];
  const client = new BridgeClient(transport, {
    buildId: 'page-build',
    ...options,
    onDiagnostic: (level, message) => diagnostics.push([level, message]),
  });
  return { transport, client, diagnostics };
}

const isType = (type: string, kind: string) => (m: Sent) => m['type'] === type && m['kind'] === kind;
const isResponseTo = (id: string) => (m: Sent) => m['kind'] === 'response' && m['correlationId'] === id;

function respond(transport: TestTransport, request: Sent, body: { payload: unknown } | { error: unknown }, id = 'h-90'): void {
  transport.deliver({ v: 1, id, kind: 'response', type: request['type'], correlationId: request['id'], ...body });
}

async function ready(options: { maxMessageBytes?: number; chunkChars?: number } = {}): Promise<Setup> {
  const s = setup(options);
  const connected = s.client.connect();
  respond(s.transport, await s.transport.next(isType('bridge.hello', 'request')), { payload: helloResult }, 'h-1');
  await connected;
  return s;
}

/** Host-side frames for a chunked message: the carrier, then its chunks. */
async function chunkedFrames(head: Envelope, payload: unknown, chunkChars: number, firstId = 100): Promise<{ carrier: Envelope; chunks: Envelope[] }> {
  const { ref, chunks } = await splitPayload(JSON.stringify(payload), 'ht-1', chunkChars);
  return {
    carrier: { ...head, transfer: ref },
    chunks: chunks.map((c, i) => ({ v: 1, id: `h-${String(firstId + i)}`, kind: 'event', type: 'transfer.chunk', payload: c })),
  };
}

afterEach(() => {
  vi.useRealTimers();
});

describe('handshake', () => {
  it('sends bridge.hello and becomes ready', async () => {
    const { transport, client } = setup();
    expect(client.state).toBe('new');
    const connected = client.connect();
    expect(client.state).toBe('connecting');
    const hello = await transport.next(isType('bridge.hello', 'request'));
    expect(hello).toEqual({ v: 1, id: 'w-1', kind: 'request', type: 'bridge.hello', payload: { protocolVersion: 1, buildId: 'page-build', page: 'editor' } });
    respond(transport, hello, { payload: helloResult });
    await expect(connected).resolves.toEqual(helloResult);
    expect(client.state).toBe('ready');
    await expect(client.connect()).rejects.toThrow(/not allowed/);
  });

  it('becomes incompatible on version_mismatch', async () => {
    const { transport, client } = setup();
    const connected = client.connect();
    respond(transport, await transport.next(isType('bridge.hello', 'request')), {
      error: { code: 'version_mismatch', message: 'host speaks 2', details: { hostProtocolVersion: 2 } },
    });
    const error = await connected.then(
      () => undefined,
      (e: unknown) => e,
    );
    expect(error).toBeInstanceOf(BridgeRequestError);
    expect((error as BridgeRequestError).code).toBe('version_mismatch');
    expect(client.state).toBe('incompatible');
    expect(() => client.emit('view.ready', { docId: 'd', surface: 'editor', seq: 1 })).toThrow(/not ready/);
  });

  it('times out, and can be retried', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    const { client } = setup();
    const connected = client.connect();
    const assertion = expect(connected).rejects.toMatchObject({ code: 'timeout' });
    await vi.advanceTimersByTimeAsync(10_000);
    await assertion;
    expect(client.state).toBe('new');
  });

  it('can be aborted', async () => {
    const { client } = setup();
    const controller = new AbortController();
    const connected = client.connect({ signal: controller.signal });
    controller.abort();
    await expect(connected).rejects.toMatchObject({ code: 'cancelled' });
  });

  it('rejects a response of the wrong type', async () => {
    const { transport, client } = setup();
    const connected = client.connect();
    const hello = await transport.next(isType('bridge.hello', 'request'));
    transport.deliver({ v: 1, id: 'h-1', kind: 'response', type: 'doc.open', correlationId: hello['id'], payload: { version: 1 } });
    await expect(connected).rejects.toMatchObject({ code: 'bad_request' });
  });

  it('refuses host requests and drops events before the handshake', async () => {
    const { transport, client, diagnostics } = setup();
    const theme = vi.fn();
    client.on('theme.changed', theme);
    transport.deliver({ v: 1, id: 'h-5', kind: 'request', type: 'doc.flush', payload: { docId: 'd' } });
    transport.deliver({ v: 1, id: 'h-6', kind: 'event', type: 'theme.changed', payload: helloResult.theme });
    const reply = await transport.next(isResponseTo('h-5'));
    expect(reply['error']).toMatchObject({ code: 'bad_request' });
    expect(theme).not.toHaveBeenCalled();
    expect(diagnostics.some(([, m]) => m.includes('before the handshake'))).toBe(true);
  });

  it('accepts a host request queued right behind the hello response', async () => {
    const { transport, client } = setup();
    client.handle('doc.flush', () => ({ version: 1, lfSha256: 'x', length: 0 }));
    const connected = client.connect();
    const hello = await transport.next(isType('bridge.hello', 'request'));
    respond(transport, hello, { payload: helloResult }, 'h-1');
    transport.deliver({ v: 1, id: 'h-2', kind: 'request', type: 'doc.flush', payload: { docId: 'd' } });
    await connected;
    expect((await transport.next(isResponseTo('h-2')))['payload']).toEqual({ version: 1, lfSha256: 'x', length: 0 });
  });
});

describe('page requests', () => {
  it('sends a request, resolves with the host result and uses the catalogue timeout', async () => {
    const { transport, client } = await ready();
    const result = client.request('clipboard.pasteImage', { docId: 'd1' });
    const sent = await transport.next(isType('clipboard.pasteImage', 'request'));
    expect(sent).toMatchObject({ v: 1, kind: 'request', type: 'clipboard.pasteImage', payload: { docId: 'd1' } });
    respond(transport, sent, { payload: { relativePath: 'assets/image-1.png' } });
    await expect(result).resolves.toEqual({ relativePath: 'assets/image-1.png' });
  });

  it('rejects with the host error reply', async () => {
    const { transport, client } = await ready();
    const result = client.request('clipboard.pasteImage', { docId: 'd1' });
    respond(transport, await transport.next(isType('clipboard.pasteImage', 'request')), { error: { code: 'forbidden', message: 'untitled' } });
    const error = await result.then(
      () => undefined,
      (e: unknown) => e,
    );
    expect(error).toBeInstanceOf(BridgeRequestError);
    expect((error as BridgeRequestError).code).toBe('forbidden');
  });

  it('times out after the catalogue timeout and refuses before the handshake', async () => {
    vi.useFakeTimers();
    const { client } = await ready();
    const result = client.request('clipboard.pasteImage', { docId: 'd1' });
    const settled = result.then(
      () => undefined,
      (e: unknown) => e,
    );
    await vi.advanceTimersByTimeAsync(30_000);
    expect(((await settled) as BridgeRequestError).code).toBe('timeout');
    // The merged request() (ADR 0235, 0245 amendment) rejects rather than throws before the handshake.
    await expect(setup().client.request('clipboard.pasteImage', { docId: 'd1' })).rejects.toThrow(/not ready/);
  });
});

describe('host requests', () => {
  it('answers with the typed handler result', async () => {
    const { transport, client } = await ready();
    const text = 'line one\r\nline two\rend';
    client.handle('doc.flush', async () => ({ version: 3, ...(await lfSha256(text)) }));
    const request = readJson('valid/doc.flush.request.json') as Envelope;
    transport.deliver(request);
    const reply = await transport.next(isResponseTo(request.id));
    expect(reply).toMatchObject({ v: 1, kind: 'response', type: 'doc.flush', correlationId: request.id });
    expect(reply['payload']).toEqual({ version: 3, ...(await lfSha256(text)) });
    expect(String(reply['id'])).toMatch(/^w-\d+$/);
  });

  it('turns a BridgeRequestError into its error reply, anything else into internal', async () => {
    const { transport, client, diagnostics } = await ready();
    client.handle('doc.applyEdits', (p) => {
      if (p.baseVersion === 2) throw new BridgeRequestError({ code: 'conflict', message: 'stale', retryable: true, details: { currentVersion: 4 } });
      throw new TypeError('boom');
    });
    const edits = { docId: 'd', edits: [], reason: 'reload', highlight: false, keepScroll: true };
    transport.deliver({ v: 1, id: 'h-7', kind: 'request', type: 'doc.applyEdits', payload: { ...edits, baseVersion: 2 } });
    transport.deliver({ v: 1, id: 'h-8', kind: 'request', type: 'doc.applyEdits', payload: { ...edits, baseVersion: 3 } });
    expect((await transport.next(isResponseTo('h-7')))['error']).toEqual({ code: 'conflict', message: 'stale', retryable: true, details: { currentVersion: 4 } });
    expect((await transport.next(isResponseTo('h-8')))['error']).toMatchObject({ code: 'internal', message: 'TypeError: boom' });
    expect(diagnostics.some(([l, m]) => l === 'error' && m.includes('boom'))).toBe(true);
  });

  it.each([
    ['an unknown type', { type: 'fs.readRelative', payload: {} }, 'unknown_type'],
    ['a page-to-host type', { type: 'bridge.hello', payload: {} }, 'unknown_type'],
    ['an event type', { type: 'doc.saved', payload: {} }, 'unknown_type'],
    ['a type without handler', { type: 'doc.getText', payload: { docId: 'd' } }, 'unknown_type'],
    ['a non-object payload', { type: 'doc.flush', payload: 'd' }, 'bad_request'],
    ['a message of another version', { v: 2, type: 'doc.flush', payload: { docId: 'd' } }, 'version_mismatch'],
  ])('answers %s with an error', async (_name, message, code) => {
    const { transport, client } = await ready();
    client.handle('doc.flush', () => ({ version: 1, lfSha256: '', length: 0 }));
    transport.deliver({ v: 1, id: 'h-9', kind: 'request', ...message });
    expect((await transport.next(isResponseTo('h-9')))['error']).toMatchObject({ code });
  });

  it('answers an oversized single message with too_large', async () => {
    const { transport } = await ready({ maxMessageBytes: 600, chunkChars: 16 });
    transport.deliver({ v: 1, id: 'h-9', kind: 'request', type: 'doc.getText', payload: { docId: 'x'.repeat(700) } });
    expect((await transport.next(isResponseTo('h-9')))['error']).toMatchObject({ code: 'too_large' });
  });
});

describe('host events', () => {
  it('reach the subscribed handler until unsubscribed', async () => {
    const { transport, client, diagnostics } = await ready();
    const theme = vi.fn();
    const off = client.on('theme.changed', theme);
    expect(() => client.on('theme.changed', theme)).toThrow(/already registered/);
    transport.deliver(readJson('valid/theme.changed.event.json'));
    expect(theme).toHaveBeenCalledTimes(1);
    expect(theme).toHaveBeenCalledWith((readJson('valid/theme.changed.event.json') as Envelope).payload);
    off();
    transport.deliver(readJson('valid/theme.changed.event.json'));
    transport.deliver({ v: 1, id: 'h-3', kind: 'event', type: 'view.ready', payload: { docId: 'd', surface: 'editor', seq: 1 } });
    transport.deliver({ v: 1, id: 'h-4', kind: 'response', type: 'doc.open', correlationId: 'w-999', payload: { version: 1 } });
    expect(theme).toHaveBeenCalledTimes(1);
    expect(diagnostics.map(([, m]) => m)).toEqual(
      expect.arrayContaining([
        "No handler for event 'theme.changed'; dropped.",
        "Dropped unknown event 'view.ready'.",
        "Dropped a late or unknown response to 'w-999'.",
      ]),
    );
  });

  it('keep running after a handler throws', async () => {
    const { transport, client, diagnostics } = await ready();
    const seen: number[] = [];
    client.on('view.reveal', (p) => {
      seen.push(p.line);
      if (p.line === 1) throw new Error('handler bug');
    });
    transport.deliver({ v: 1, id: 'h-3', kind: 'event', type: 'view.reveal', payload: { docId: 'd', line: 1 } });
    transport.deliver({ v: 1, id: 'h-4', kind: 'event', type: 'view.reveal', payload: { docId: 'd', line: 2 } });
    expect(seen).toEqual([1, 2]);
    expect(diagnostics.some(([l, m]) => l === 'error' && m.includes('handler bug'))).toBe(true);
  });
});

describe('chunking', () => {
  const small = { maxMessageBytes: 600, chunkChars: 16 };

  it('reassembles a chunked host request, and later messages wait for it', async () => {
    const { transport, client } = await ready(small);
    const order: string[] = [];
    const content = 'résumé 😀 "quoted" \\ line\r\n'.repeat(40);
    client.handle('doc.open', (p) => {
      order.push(`open:${String(p.content.length)}`);
      return { version: p.version };
    });
    client.on('theme.changed', (p) => order.push(`theme:${p.mode}`));
    const payload: DocOpenPayload = { docId: 'd', displayName: 'big.md', languageId: 'markdown', newLineEol: 'crlf', content, version: 1, readOnly: false };
    const { carrier, chunks } = await chunkedFrames({ v: 1, id: 'h-20', kind: 'request', type: 'doc.open' }, payload, small.chunkChars);

    transport.deliver(carrier);
    transport.deliver({ v: 1, id: 'h-21', kind: 'event', type: 'theme.changed', payload: { mode: 'light', accent: '#000', reducedMotion: false } });
    expect(order).toEqual([]);
    for (const chunk of [...chunks].reverse()) transport.deliver(chunk);

    expect((await transport.next(isResponseTo('h-20')))['payload']).toEqual({ version: 1 });
    expect(order).toEqual([`open:${String(content.length)}`, 'theme:light']);
  });

  it('answers a corrupted chunked request with bad_request', async () => {
    const { transport, client } = await ready(small);
    client.handle('doc.getText', () => ({ version: 1, content: '' }));
    const { carrier, chunks } = await chunkedFrames({ v: 1, id: 'h-30', kind: 'request', type: 'doc.getText' }, { docId: 'a'.repeat(200) }, small.chunkChars);
    const broken = chunks.map((c, i) => (i === 3 ? { ...c, payload: { ...(c.payload as TransferChunk), data: 'b'.repeat(16) } } : c));
    transport.deliver(carrier);
    for (const chunk of broken) transport.deliver(chunk);
    expect((await transport.next(isResponseTo('h-30')))['error']).toMatchObject({ code: 'bad_request', message: expect.stringContaining('SHA-256') as unknown });
  });

  it('times out a chunked request with a missing chunk and releases the queue', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    const { transport, client } = await ready(small);
    client.handle('doc.getText', () => ({ version: 1, content: '' }));
    const reveal = vi.fn();
    client.on('view.reveal', reveal);
    const { carrier, chunks } = await chunkedFrames({ v: 1, id: 'h-40', kind: 'request', type: 'doc.getText' }, { docId: 'z'.repeat(200) }, small.chunkChars);
    transport.deliver(carrier);
    for (const chunk of chunks.filter((_, i) => i !== 2)) transport.deliver(chunk);
    transport.deliver({ v: 1, id: 'h-41', kind: 'event', type: 'view.reveal', payload: { docId: 'd', line: 9 } });
    await vi.advanceTimersByTimeAsync(9_999);
    expect(reveal).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);
    expect((await transport.next(isResponseTo('h-40')))['error']).toMatchObject({ code: 'timeout' });
    expect(reveal).toHaveBeenCalledTimes(1);
  });

  it('sends a large event as a carrier plus chunks within the size limit', async () => {
    const { transport, client } = await ready(small);
    const text = 'pasted 🚀 text\r\n'.repeat(60) + 'lone \uD800 end';
    await client.emit('doc.changed', {
      docId: 'd',
      baseVersion: 1,
      version: 2,
      altVersionId: 2,
      origin: 'user',
      changes: [{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text }],
    });

    const carrier = await transport.next(isType('doc.changed', 'event'));
    expect(carrier['payload']).toBeUndefined();
    const ref = carrier['transfer'] as TransferRef;
    expect(ref.transferId).toBe('wt-1');
    const chunkFrames = transport.sent.filter(isType('transfer.chunk', 'event'));
    expect(chunkFrames).toHaveLength(ref.chunkCount);
    for (const frame of transport.sent) expect(utf8Length(JSON.stringify(frame))).toBeLessThanOrEqual(small.maxMessageBytes);

    const assembler = new TransferAssembler(small.chunkChars, 1 << 20, 1);
    expect(assembler.begin(ref)).toBeUndefined();
    let last;
    for (const frame of chunkFrames) last = await assembler.add(frame['payload'] as TransferChunk);
    if (last?.status !== 'completed') throw new Error(`transfer ${String(last?.status)}`);
    const received = JSON.parse(last.payloadJson) as { changes: { text: string }[] };
    expect(received.changes[0]?.text).toBe(text.replace('\uD800', '�'));
  });

  it('keeps send order while a chunked message is being hashed', async () => {
    const { transport, client } = await ready(small);
    const big = client.emit('log.write', { level: 'info', message: 'x'.repeat(1000) });
    const after = client.emit('view.ready', { docId: 'd', surface: 'editor', seq: 1 });
    await Promise.all([big, after]);
    const types = transport.sent.slice(1).map((m) => m['type']);
    expect(types[0]).toBe('log.write');
    expect(types.at(-1)).toBe('view.ready');
    expect(types.slice(1, -1).every((t) => t === 'transfer.chunk')).toBe(true);
  });
});

describe('sending', () => {
  it('replaces lone surrogates so the host can parse every string', async () => {
    const { transport, client } = await ready();
    await client.emit('log.write', { level: 'warn', message: 'bad \uDC00 tail 😀' });
    expect((await transport.next(isType('log.write', 'event')))['payload']).toEqual({ level: 'warn', message: 'bad � tail 😀' });
  });

  it('refuses events before the handshake', () => {
    const { client } = setup();
    expect(() => client.emit('view.ready', { docId: 'd', surface: 'editor', seq: 1 })).toThrow(/not ready/);
  });
});

describe('page requests (ADR 0235)', () => {
  it('sends a typed request and resolves with the host result', async () => {
    const { transport, client } = await ready();
    const result = client.request('link.open', { docId: 'd', href: 'https://example.com/' });
    const sent = await transport.next(isType('link.open', 'request'));
    expect(sent['payload']).toEqual({ docId: 'd', href: 'https://example.com/' });
    respond(transport, sent, { payload: { opened: true, outcome: 'external' } });
    await expect(result).resolves.toEqual({ opened: true, outcome: 'external' });
  });

  it('rejects with the host error reply', async () => {
    const { transport, client } = await ready();
    const result = client.request('content.requestRemote', { docId: 'd' });
    respond(transport, await transport.next(isType('content.requestRemote', 'request')), { error: { code: 'not_found', message: 'no such document' } });
    await expect(result).rejects.toMatchObject({ code: 'not_found' });
  });

  it('times out with the catalogue timeout', async () => {
    vi.useFakeTimers();
    const { transport, client } = await ready();
    const result = client.request('content.requestRemote', { docId: 'd' });
    const failed = expect(result).rejects.toMatchObject({ code: 'timeout' });
    await transport.next(isType('content.requestRemote', 'request'));
    await vi.advanceTimersByTimeAsync(10_000);
    await failed;
  });

  it('refuses requests before the handshake', async () => {
    const { client } = setup();
    await expect(client.request('link.open', { docId: 'd', href: '#x' })).rejects.toThrow(/not ready/);
  });
});

describe('dispose', () => {
  it('fails pending requests and stops listening', async () => {
    const { transport, client } = setup();
    const connected = client.connect();
    await transport.next(isType('bridge.hello', 'request'));
    expect(transport.listenerCount).toBe(1);
    client.dispose();
    await expect(connected).rejects.toMatchObject({ code: 'cancelled' });
    expect(client.state).toBe('disposed');
    expect(transport.listenerCount).toBe(0);
    client.dispose();
  });
});

describe('BridgeRequestError', () => {
  it('reads currentVersion from a conflict golden', () => {
    const golden = readJson('valid/doc.applyEdits.response.conflict.json') as { error: ConstructorParameters<typeof BridgeRequestError>[0] };
    const error = new BridgeRequestError(golden.error);
    expect(error.code).toBe('conflict');
    expect(error.currentVersion).toBe(4);
    expect(error.retryable).toBe(true);
    expect(error.toBridgeError()).toEqual(golden.error);
  });
});
