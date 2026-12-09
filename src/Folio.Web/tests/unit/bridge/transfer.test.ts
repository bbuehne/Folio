import { describe, expect, it } from 'vitest';
import type { Envelope, TransferChunk, TransferRef } from '../../../src/bridge/protocol';
import { splitPayload, TransferAssembler, type TransferUpdate } from '../../../src/bridge/transfer';
import { readJson } from './fixtures';

async function feed(assembler: TransferAssembler, chunks: readonly TransferChunk[]): Promise<TransferUpdate[]> {
  const updates: TransferUpdate[] = [];
  for (const chunk of chunks) updates.push(await assembler.add(chunk));
  return updates;
}

describe('chunked golden (shared with the xUnit suite)', () => {
  const fixture = readJson('transfer/doc.getText.chunked.json') as {
    chunkChars: number;
    payloadJson: string;
    payload: { content: string };
    carrier: Envelope & { transfer: TransferRef };
    chunks: (Envelope & { payload: TransferChunk })[];
  };
  const chunks = fixture.chunks.map((e) => e.payload);

  it('re-splits to the same reference and chunks', async () => {
    const { ref, chunks: resplit } = await splitPayload(fixture.payloadJson, fixture.carrier.transfer.transferId, fixture.chunkChars);
    expect(ref).toEqual(fixture.carrier.transfer);
    expect(resplit).toEqual(chunks);
  });

  it.each([
    ['in order', (c: TransferChunk[]) => c],
    ['reversed', (c: TransferChunk[]) => [...c].reverse()],
    ['odd then even', (c: TransferChunk[]) => [...c.filter((_, i) => i % 2 === 1), ...c.filter((_, i) => i % 2 === 0)]],
  ])('reassembles %s', async (_name, order) => {
    const assembler = new TransferAssembler(fixture.chunkChars, 1 << 20, 1);
    expect(assembler.begin(fixture.carrier.transfer)).toBeUndefined();
    const last = (await feed(assembler, order(chunks))).at(-1);
    expect(last).toEqual({ status: 'completed', transferId: 'wt-1', payloadJson: fixture.payloadJson });
    expect((JSON.parse(fixture.payloadJson) as { content: string }).content).toBe(fixture.payload.content);
    expect(assembler.openCount).toBe(0);
  });
});

describe('splitPayload', () => {
  it('never ends a chunk inside a surrogate pair', async () => {
    const payload = Array.from({ length: 50 }, (_, i) => `${'x'.repeat(i % 3)}😀\r\n"\\é`).join('');
    for (const size of [2, 3, 7, 8, 64]) {
      const { ref, chunks } = await splitPayload(payload, 't', size);
      expect(chunks.map((c) => c.data).join('')).toBe(payload);
      expect(ref.chunkCount).toBe(chunks.length);
      for (const c of chunks) {
        expect(c.data.length).toBeGreaterThan(0);
        expect(c.data.length).toBeLessThanOrEqual(size);
        expect(/[\uD800-\uDBFF]$/.test(c.data)).toBe(false);
      }
    }
  });

  it('rejects an empty payload and tiny chunks', async () => {
    await expect(splitPayload('', 't', 8)).rejects.toThrow(RangeError);
    await expect(splitPayload('abc', 't', 1)).rejects.toThrow(RangeError);
  });
});

describe('TransferAssembler', () => {
  async function opened(text = 'abcdefghijklmnopqrstuvwx'): Promise<{ assembler: TransferAssembler; ref: TransferRef; chunks: TransferChunk[] }> {
    const { ref, chunks } = await splitPayload(text, 't', 8);
    const assembler = new TransferAssembler(8, 1 << 20, 4);
    expect(assembler.begin(ref)).toBeUndefined();
    return { assembler, ref, chunks };
  }

  it('fails a corrupted chunk on the SHA-256 check', async () => {
    const { assembler, chunks } = await opened();
    const corrupted = chunks.map((c, i) => (i === 1 ? { ...c, data: 'IJKLMNOP' } : c));
    const last = (await feed(assembler, corrupted)).at(-1);
    expect(last?.status).toBe('failed');
    expect(last?.status === 'failed' && last.error.message).toContain('SHA-256');
  });

  it('keeps a transfer with a missing chunk pending until it expires', async () => {
    const { assembler, chunks } = await opened();
    const [first, second, third] = chunks;
    if (first === undefined || second === undefined || third === undefined) throw new Error('need 3 chunks');
    expect((await feed(assembler, [first, third])).map((u) => u.status)).toEqual(['pending', 'pending']);
    const expired = assembler.expire('t');
    expect(expired?.status === 'failed' && expired.error.code).toBe('timeout');
    expect((await assembler.add(second)).status).toBe('ignored');
    expect(assembler.expire('t')).toBeUndefined();
  });

  it('fails duplicate, out-of-range and overlong chunks', async () => {
    const { assembler, chunks } = await opened();
    const [first, second] = chunks;
    if (first === undefined || second === undefined) throw new Error('need 2 chunks');
    await assembler.add(first);
    expect((await assembler.add(first)).status).toBe('failed');

    expect((await (await opened()).assembler.add({ ...first, index: 7 })).status).toBe('failed');
    expect((await (await opened()).assembler.add({ ...second, data: 'way too long' })).status).toBe('failed');
  });

  it('refuses duplicate ids, oversized transfers, too many open and impossible chunk counts', () => {
    const assembler = new TransferAssembler(8, 100, 2);
    const ref = (id: string, total: number): TransferRef => ({ transferId: id, totalLength: total, chunkCount: Math.ceil(total / 8), sha256: '0'.repeat(64) });
    expect(assembler.begin(ref('a', 40))).toBeUndefined();
    expect(assembler.begin(ref('a', 40))?.code).toBe('bad_request');
    expect(assembler.begin(ref('b', 101))?.code).toBe('too_large');
    expect(assembler.begin(ref('b', 61))?.code).toBe('too_large');
    expect(assembler.begin(ref('b', 60))).toBeUndefined();
    expect(assembler.begin(ref('c', 1))?.code).toBe('too_large');
    expect(new TransferAssembler(8, 100, 2).begin({ ...ref('d', 40), chunkCount: 40 })?.code).toBe('bad_request');
  });
});
