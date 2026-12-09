/**
 * tests/bridge-contract/text/editor-roundtrip.json (ADR 0120): the doc.changed events the real
 * editor sends (asserted in tests/e2e/monaco.spec.ts), applied to a reference of Core's document
 * model (asserted for TextDocument in BridgeContractTests.cs).
 */
import { describe, expect, it } from 'vitest';
import type { TextEdit } from '../../../src/bridge/protocol';
import { sha256Hex } from '../../../src/bridge/text';
import { readJson } from './fixtures';

type Eol = '\r\n' | '\n' | '\r' | '';

/**
 * Core's model (ADR 0034): lines that each keep their own terminator; the structure is parsed
 * once and never re-derived from the text, so a lone CR that ends up before a LF stays two lines;
 * a line break inside inserted text becomes the document's new-line ending.
 */
class LineDocument {
  lines: { text: string; eol: Eol }[];

  constructor(
    text: string,
    readonly newLine: Eol,
  ) {
    this.lines = [];
    const re = /\r\n|\r|\n/g;
    let start = 0;
    for (let m = re.exec(text); m !== null; m = re.exec(text)) {
      this.lines.push({ text: text.slice(start, m.index), eol: m[0] as Eol });
      start = m.index + m[0].length;
    }

    this.lines.push({ text: text.slice(start), eol: '' });
  }

  get text(): string {
    return this.lines.map((l) => l.text + l.eol).join('');
  }

  get lfText(): string {
    return this.lines.map((l, i) => l.text + (i < this.lines.length - 1 ? '\n' : '')).join('');
  }

  /** One batch: ranges refer to the model before the batch and do not overlap. */
  apply(edits: readonly TextEdit[]): void {
    const sorted = [...edits].sort((a, b) => b.range.startLine - a.range.startLine || b.range.startColumn - a.range.startColumn);
    for (const e of sorted) this.#applyOne(e);
  }

  #applyOne(e: TextEdit): void {
    const { startLine, startColumn, endLine, endColumn } = e.range;
    const first = this.lines[startLine - 1];
    const last = this.lines[endLine - 1];
    if (first === undefined || last === undefined) throw new Error('range outside the document');
    const head = first.text.slice(0, startColumn - 1);
    const tail = last.text.slice(endColumn - 1);
    const tailEol = last.eol;
    const pieces = e.text.split(/\r\n|\r|\n/);
    const replacement: { text: string; eol: Eol }[] = pieces.map((p, i) => ({ text: p, eol: i < pieces.length - 1 ? this.newLine : '' }));
    const firstPiece = replacement[0];
    const lastPiece = replacement[replacement.length - 1];
    if (firstPiece === undefined || lastPiece === undefined) throw new Error('unreachable');
    firstPiece.text = head + firstPiece.text;
    lastPiece.text += tail;
    lastPiece.eol = tailEol;
    this.lines.splice(startLine - 1, endLine - startLine + 1, ...replacement);
  }
}

interface RoundTripCase {
  name: string;
  before: string;
  coreNewLineEnding: 'crlf' | 'lf' | 'cr';
  events: { origin: string; changes: TextEdit[] }[];
  after: string;
  flush: { lfSha256: string; length: number };
}

const { cases } = readJson('text/editor-roundtrip.json') as { cases: RoundTripCase[] };
const NEW_LINE: Record<RoundTripCase['coreNewLineEnding'], Eol> = { crlf: '\r\n', lf: '\n', cr: '\r' };

describe('editor round trip golden (shared with Playwright and TextDocument)', () => {
  it('covers mixed EOL, lone CR, a CR-dominant file, astral text, multi-cursor and undo', () => {
    expect(cases.some((c) => c.before.includes('\r\n') && /\r(?!\n)/.test(c.before) && /(?<!\r)\n/.test(c.before))).toBe(true);
    expect(cases.some((c) => c.coreNewLineEnding === 'cr')).toBe(true);
    expect(cases.some((c) => /\p{Extended_Pictographic}/u.test(c.before))).toBe(true);
    expect(cases.some((c) => c.events.some((e) => e.changes.length > 1))).toBe(true);
    expect(cases.some((c) => c.events.some((e) => e.origin === 'undo'))).toBe(true);
  });

  it.each(cases.map((c) => [c.name, c] as const))('%s', async (_name, c) => {
    const doc = new LineDocument(c.before, NEW_LINE[c.coreNewLineEnding]);
    for (const event of c.events) doc.apply(event.changes);
    expect(doc.text).toBe(c.after);
    // The page's flush hash (Monaco text with LF) equals Core's over its own line structure.
    expect({ lfSha256: await sha256Hex(doc.lfText), length: doc.lfText.length }).toEqual(c.flush);
  });

  it('keeps a CR before a LF as two lines after the line between them is emptied', () => {
    const doc = new LineDocument('x\ry\nz', '\n');
    doc.apply([{ range: { startLine: 2, startColumn: 1, endLine: 2, endColumn: 2 }, text: '' }]);
    expect(doc.text).toBe('x\r\nz');
    expect(doc.lines).toHaveLength(3);
    expect(doc.lfText).toBe('x\n\nz');
  });
});
