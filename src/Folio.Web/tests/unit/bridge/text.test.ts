import { describe, expect, it } from 'vitest';
import { fromMonacoChanges, type MonacoContentChange } from '../../../src/bridge/monaco';
import type { TextEdit } from '../../../src/bridge/protocol';
import { lfSha256, normalizeToLf, toWellFormed, utf8Length } from '../../../src/bridge/text';
import { readJson } from './fixtures';

describe('lfSha256 (golden shared with TextDocument.ComputeLfNormalizedSha256)', () => {
  const { cases } = readJson('text/lf-sha256.json') as { cases: { name: string; text: string; lfSha256: string; length: number }[] };

  it('keeps the required cases', () => {
    const texts = cases.map((c) => c.text);
    expect(texts.some((t) => t.includes('\r\n'))).toBe(true);
    expect(texts.some((t) => /\r(?!\n)/.test(t))).toBe(true);
    expect(texts.some((t) => /\p{Extended_Pictographic}/u.test(t))).toBe(true);
    expect(texts.some((t) => toWellFormed(t) !== t)).toBe(true);
  });

  it.each(cases.map((c) => [c.name, c] as const))('%s', async (_name, c) => {
    expect(await lfSha256(c.text)).toEqual({ lfSha256: c.lfSha256, length: c.length });
  });
});

describe('text helpers', () => {
  it('replaces lone surrogates only', () => {
    expect(toWellFormed('a\uD800b\uDC00c😀')).toBe('a�b�c😀');
    expect(toWellFormed('\uDE00\uD83D')).toBe('��');
    const clean = 'plain text';
    expect(toWellFormed(clean)).toBe(clean);
  });

  it.each(['', 'ascii', 'é', '中文', '😀', 'a\uD800', '\uDC00z', '\r\n\u0000'])('utf8Length(%j) matches TextEncoder', (text) => {
    expect(utf8Length(text)).toBe(new TextEncoder().encode(text).length);
  });

  it('normalizes every line terminator to LF', () => {
    expect(normalizeToLf('a\r\nb\rc\nd\r\r\n')).toBe('a\nb\nc\nd\n\n');
  });
});

/** Reference apply with Core's line model: lines end at CRLF, CR or LF; columns are UTF-16. */
function offsetOf(text: string, line: number, column: number): number {
  let offset = 0;
  for (let current = 1; current < line; current++) {
    const match = /\r\n|\r|\n/g;
    match.lastIndex = offset;
    const found = match.exec(text);
    if (found === null) throw new Error(`line ${String(line)} is past the end`);
    offset = found.index + found[0].length;
  }

  return offset + column - 1;
}

function applyOne(text: string, edit: TextEdit): string {
  const start = offsetOf(text, edit.range.startLine, edit.range.startColumn);
  const end = offsetOf(text, edit.range.endLine, edit.range.endColumn);
  return text.slice(0, start) + edit.text + text.slice(end);
}

function applyBatch(text: string, edits: readonly TextEdit[]): string {
  const spans = edits
    .map((e) => ({ start: offsetOf(text, e.range.startLine, e.range.startColumn), end: offsetOf(text, e.range.endLine, e.range.endColumn), text: e.text }))
    .sort((a, b) => b.start - a.start);
  return spans.reduce((acc, s) => acc.slice(0, s.start) + s.text + acc.slice(s.end), text);
}

describe('doc.changed mapping (golden shared with TextDocument.ApplyEdits)', () => {
  const { cases } = readJson('text/doc-changed-apply.json') as {
    cases: { name: string; before: string; monacoChanges: MonacoContentChange[]; changes: TextEdit[]; after: string }[];
  };

  it.each(cases.map((c) => [c.name, c] as const))('%s', (_name, c) => {
    const edits = fromMonacoChanges(c.monacoChanges);
    expect(edits).toEqual(c.changes);
    // Monaco orders changes from the end of the document, so sequential application is valid...
    expect(edits.reduce(applyOne, c.before)).toBe(c.after);
    // ...and every range refers to the text before the event, so a batch apply agrees.
    expect(applyBatch(c.before, edits)).toBe(c.after);
  });
});
