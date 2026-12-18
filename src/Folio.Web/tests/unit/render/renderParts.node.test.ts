// The render worker's answer in parts (folio-3h5, ADR 0807): split in the worker, put together on the page. Node
// environment: both halves are DOM-free.
import { describe, expect, it } from 'vitest';
import { type Block, keyLength } from '../../../src/render/blocks';
import { blockWeight, type RenderMessage, ResponseAssembler, toMessages } from '../../../src/render/renderParts';
import { MarkdownRenderer, type RenderResponse } from '../../../src/render/renderer';

function render(text: string, id = 1, baseId: number | null = null, renderer = new MarkdownRenderer()): RenderResponse {
  const r = renderer.render({ id, text, baseId });
  expect(r.error).toBeUndefined();
  return r;
}

const paragraphs = (n: number): string => Array.from({ length: n }, (_, i) => `Paragraph ${String(i)} with **bold** and \`code\`.\n`).join('\n');

/** Through structured clone, as postMessage delivers each message. */
const deliver = (messages: readonly RenderMessage[], assembler = new ResponseAssembler()): (RenderResponse | undefined)[] =>
  messages.map((m) => assembler.add(structuredClone(m)));

describe('render answer in parts', () => {
  it('reads the serialized length a block key records', () => {
    const r = render('# Title\n\nSome text.\n');
    for (const block of r.blocks) expect(keyLength(block.key)).toBeGreaterThan(0);
    expect(keyLength('not a key')).toBe(0);
    expect(keyLength('')).toBe(0);
  });

  it('sends a typical document as one message, the end, exactly as rendered', () => {
    const r = render(paragraphs(50));
    const messages = toMessages(r);
    expect(messages).toHaveLength(1);
    expect(messages[0]).toEqual({ part: 'end', response: r });
    expect(deliver(messages)[0]).toEqual(r);
  });

  it('splits a large answer into parts within the budget and puts it back together in order', () => {
    const r = render(paragraphs(400));
    const budget = 2000;
    const messages = toMessages(r, budget);
    expect(messages.length).toBeGreaterThan(5);
    expect(messages.slice(0, -1).every((m) => m.part === 'blocks')).toBe(true);
    expect(messages.at(-1)?.part).toBe('end');
    for (const m of messages) {
      const blocks = m.part === 'blocks' ? m.blocks : m.response.blocks;
      const weight = blocks.reduce((s, b) => s + blockWeight(b), 0);
      expect(blocks.length === 1 || weight <= budget).toBe(true);
    }

    const results = deliver(messages);
    expect(results.slice(0, -1).every((x) => x === undefined)).toBe(true);
    expect(results.at(-1)).toEqual(r);
  });

  it('puts a block heavier than the budget in a part of its own', () => {
    const big = `\`\`\`\n${'x'.repeat(5000)}\n\`\`\`\n`;
    const r = render(`one\n\n${big}\ntwo\n`);
    const messages = toMessages(r, 1000);
    const sizes = messages.map((m) => (m.part === 'blocks' ? m.blocks.length : m.response.blocks.length));
    expect(sizes.reduce((a, b) => a + b, 0)).toBe(r.blocks.length);
    expect(deliver(messages).at(-1)).toEqual(r);
  });

  it('weighs blocks sent without a node (kept by the page) by their key only', () => {
    const renderer = new MarkdownRenderer();
    const first = render(paragraphs(30), 1, null, renderer);
    const second = render(`${paragraphs(30)}\nOne more.\n`, 2, 1, renderer);
    const kept = second.blocks.filter((b) => b.node === undefined);
    expect(kept.length).toBeGreaterThan(20);
    for (const b of kept) expect(blockWeight(b)).toBe(b.key.length);
    const built = first.blocks[0] as Block;
    expect(blockWeight(built)).toBe(keyLength(built.key));
  });

  it('keeps the parts of different answers apart and forgets them on clear', () => {
    const a = render(paragraphs(200), 1);
    const b = render(paragraphs(120), 2);
    const ma = toMessages(a, 1500);
    const mb = toMessages(b, 1500);
    const assembler = new ResponseAssembler();
    // An answer's parts end before the next one starts (the worker answers in order), but a part of an answer the page
    // dropped may be followed by a cleared assembler (the worker failed): nothing of it may leak into the next answer.
    for (const m of ma.slice(0, 2)) expect(assembler.add(m)).toBeUndefined();
    assembler.clear();
    const out = mb.map((m) => assembler.add(m));
    expect(out.at(-1)).toEqual(b);
    expect(deliver(ma, assembler).at(-1)).toEqual(a);
  });

  it('sends an error answer as its end alone', () => {
    const failed: RenderResponse = { id: 7, blocks: [], lineCount: 1, parseMs: 0, hastMs: 0, blocksMs: 0, remoteBlocked: 0, error: 'boom' };
    expect(toMessages(failed)).toEqual([{ part: 'end', response: failed }]);
  });
});
