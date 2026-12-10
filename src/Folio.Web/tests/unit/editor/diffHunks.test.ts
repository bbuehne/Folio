import { describe, expect, it } from 'vitest';
import type { TextEdit } from '../../../src/bridge/protocol';
import { hunkAtLine, hunkCaption, hunkEdit, hunkEdits, hunkLine, stepHunk, type LineChange, type LineSource } from '../../../src/editor/diffHunks';

/** A model of `text` lines, like Monaco's: line breaks are not part of a line. */
function lines(text: string): LineSource & { readonly text: string } {
  const parts = text.split('\n');
  return {
    text,
    getLineCount: () => parts.length,
    getLineMaxColumn: (line) => (parts[line - 1] ?? '').length + 1,
    getLineContent: (line) => parts[line - 1] ?? '',
  };
}

/** Offset of a 1-based position in `text` (LF breaks). */
function offsetOf(text: string, line: number, column: number): number {
  const parts = text.split('\n');
  let offset = 0;
  for (let i = 0; i < line - 1; i++) offset += (parts[i] ?? '').length + 1;
  return offset + column - 1;
}

/** Applies non-overlapping edits against `text` the way a model batch does. */
function apply(text: string, edits: readonly TextEdit[]): string {
  const sorted = edits
    .map((e) => ({ from: offsetOf(text, e.range.startLine, e.range.startColumn), to: offsetOf(text, e.range.endLine, e.range.endColumn), text: e.text }))
    .sort((a, b) => b.from - a.from || b.to - a.to);
  for (let i = 1; i < sorted.length; i++) {
    const earlier = sorted[i];
    const later = sorted[i - 1];
    if (earlier !== undefined && later !== undefined) expect(earlier.to).toBeLessThanOrEqual(later.from);
  }

  let result = text;
  for (const e of sorted) result = result.slice(0, e.from) + e.text + result.slice(e.to);
  return result;
}

/**
 * Reference line diff in Monaco's `ILineChange` convention (longest common subsequence). Not Monaco's algorithm: it only
 * has to produce valid hunks for the edit mapping to be checked against.
 */
function lineChanges(original: string[], modified: string[]): LineChange[] {
  const n = original.length;
  const m = modified.length;
  const width = m + 1;
  const table = new Array<number>((n + 1) * width).fill(0);
  const at = (i: number, j: number): number => table[i * width + j] ?? 0;
  for (let i = n - 1; i >= 0; i--) {
    for (let j = m - 1; j >= 0; j--) {
      table[i * width + j] = original[i] === modified[j] ? at(i + 1, j + 1) + 1 : Math.max(at(i + 1, j), at(i, j + 1));
    }
  }

  const changes: LineChange[] = [];
  let i = 0;
  let j = 0;
  while (i < n || j < m) {
    if (i < n && j < m && original[i] === modified[j]) {
      i++;
      j++;
      continue;
    }

    const oi = i;
    const mj = j;
    while ((i < n || j < m) && !(i < n && j < m && original[i] === modified[j])) {
      if (j < m && (i >= n || at(i, j + 1) >= at(i + 1, j))) j++;
      else i++;
    }

    changes.push({
      originalStartLineNumber: i > oi ? oi + 1 : oi,
      originalEndLineNumber: i > oi ? i : 0,
      modifiedStartLineNumber: j > mj ? mj + 1 : mj,
      modifiedEndLineNumber: j > mj ? j : 0,
    });
  }

  return changes;
}

/** The value, or a failed test when the lookup found nothing. */
function req<T>(value: T | undefined): T {
  if (value === undefined) throw new Error('Expected a value.');
  return value;
}

const split = (text: string): string[] => text.split('\n');

describe('hunkEdit', () => {
  it('replaces the buffer lines with the disk lines of a changed block', () => {
    const disk = 'a\nB\nC\nd';
    const buffer = 'a\nb\nc\nd';
    const [change] = lineChanges(split(disk), split(buffer));
    expect(change).toEqual({ originalStartLineNumber: 2, originalEndLineNumber: 3, modifiedStartLineNumber: 2, modifiedEndLineNumber: 3 });
    const edit = hunkEdit(req(change), lines(disk), lines(buffer));
    expect(edit).toEqual({ range: { startLine: 2, startColumn: 1, endLine: 3, endColumn: 2 }, text: 'B\nC' });
    expect(apply(buffer, [edit])).toBe(disk);
  });

  it('inserts disk-only lines after the buffer line before them', () => {
    const disk = 'a\nx\ny\nb';
    const buffer = 'a\nb';
    const [change] = lineChanges(split(disk), split(buffer));
    expect(change).toEqual({ originalStartLineNumber: 2, originalEndLineNumber: 3, modifiedStartLineNumber: 1, modifiedEndLineNumber: 0 });
    const edit = hunkEdit(req(change), lines(disk), lines(buffer));
    expect(edit).toEqual({ range: { startLine: 1, startColumn: 2, endLine: 1, endColumn: 2 }, text: '\nx\ny' });
    expect(apply(buffer, [edit])).toBe(disk);
  });

  it('inserts disk-only lines before the first buffer line', () => {
    const disk = 'x\na';
    const buffer = 'a';
    const [change] = lineChanges(split(disk), split(buffer));
    const edit = hunkEdit(req(change), lines(disk), lines(buffer));
    expect(edit).toEqual({ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: 'x\n' });
    expect(apply(buffer, [edit])).toBe(disk);
  });

  it('deletes buffer-only lines in the middle with their line break', () => {
    const disk = 'a\nd';
    const buffer = 'a\nb\nc\nd';
    const [change] = lineChanges(split(disk), split(buffer));
    const edit = hunkEdit(req(change), lines(disk), lines(buffer));
    expect(edit).toEqual({ range: { startLine: 2, startColumn: 1, endLine: 4, endColumn: 1 }, text: '' });
    expect(apply(buffer, [edit])).toBe(disk);
  });

  it('deletes buffer-only lines at the end with the break before them', () => {
    const disk = 'a';
    const buffer = 'a\nb\nc';
    const [change] = lineChanges(split(disk), split(buffer));
    const edit = hunkEdit(req(change), lines(disk), lines(buffer));
    expect(edit).toEqual({ range: { startLine: 1, startColumn: 2, endLine: 3, endColumn: 2 }, text: '' });
    expect(apply(buffer, [edit])).toBe(disk);
  });

  it('deletes buffer-only lines at the start', () => {
    const disk = 'c';
    const buffer = 'a\nb\nc';
    const [change] = lineChanges(split(disk), split(buffer));
    expect(apply(buffer, [hunkEdit(req(change), lines(disk), lines(buffer))])).toBe(disk);
  });

  it('handles the final-newline state: the disk ends with a newline, the buffer does not', () => {
    // "a\nb\n" is the lines a, b and an empty last line.
    const disk = 'a\nb\n';
    const buffer = 'a\nb';
    const [change] = lineChanges(split(disk), split(buffer));
    expect(apply(buffer, [hunkEdit(req(change), lines(disk), lines(buffer))])).toBe(disk);
  });

  it('handles the final-newline state the other way round', () => {
    const disk = 'a\nb';
    const buffer = 'a\nb\n';
    const [change] = lineChanges(split(disk), split(buffer));
    expect(apply(buffer, [hunkEdit(req(change), lines(disk), lines(buffer))])).toBe(disk);
  });

  it('turns an empty-line difference into a replacement, never an empty edit', () => {
    const disk = 'a\n\nb';
    const buffer = 'a\nx\nb';
    const [change] = lineChanges(split(disk), split(buffer));
    const edit = hunkEdit(req(change), lines(disk), lines(buffer));
    expect(edit.text).toBe('');
    expect(edit.range).toEqual({ startLine: 2, startColumn: 1, endLine: 2, endColumn: 2 });
    expect(apply(buffer, [edit])).toBe(disk);
  });

  it('rejects a change that covers no lines on either side', () => {
    expect(() => hunkEdit({ originalStartLineNumber: 1, originalEndLineNumber: 0, modifiedStartLineNumber: 1, modifiedEndLineNumber: 0 }, lines('a'), lines('a'))).toThrow(RangeError);
  });
});

describe('hunkEdits', () => {
  it('accepting every hunk as one batch makes the buffer equal the disk text', () => {
    const disk = 'one\ntwo\nthree\nfour\nfive\nsix\nseven';
    const buffer = 'one\nTWO\nthree\nfive\nextra\nsix\nseven\neight';
    const changes = lineChanges(split(disk), split(buffer));
    expect(changes.length).toBeGreaterThan(2);
    expect(apply(buffer, hunkEdits(changes, lines(disk), lines(buffer)))).toBe(disk);
  });

  it('merges two insertions at the same point into one edit', () => {
    const disk = 'd\n\nb';
    const buffer = '';
    const changes = lineChanges(split(disk), split(buffer));
    expect(changes).toHaveLength(2);
    const edits = hunkEdits(changes, lines(disk), lines(buffer));
    expect(edits).toEqual([{ range: { startLine: 1, startColumn: 1, endLine: 1, endColumn: 1 }, text: 'd\n\nb' }]);
    expect(apply(buffer, edits)).toBe(disk);
  });

  it('accepting one hunk leaves every other hunk as it was', () => {
    const disk = 'a\nb\nc\nd\ne\nf\ng';
    const buffer = 'a\nB\nc\nd\nE\nf\ng';
    const changes = lineChanges(split(disk), split(buffer));
    expect(changes).toHaveLength(2);
    expect(apply(buffer, [hunkEdit(req(changes[0]), lines(disk), lines(buffer))])).toBe('a\nb\nc\nd\nE\nf\ng');
    expect(apply(buffer, [hunkEdit(req(changes[1]), lines(disk), lines(buffer))])).toBe('a\nB\nc\nd\ne\nf\ng');
  });

  it('agrees with a reference diff on many generated pairs (accept one, accept all, accept in sequence)', () => {
    // Deterministic pseudo-random generator, no flakiness.
    let seed = 12345;
    const random = (n: number): number => {
      seed = (seed * 1103515245 + 12345) & 0x7fffffff;
      return seed % n;
    };
    const alphabet = ['', 'a', 'b', 'c', 'd', 'e'];
    const make = (): string[] => Array.from({ length: 1 + random(9) }, () => req(alphabet[random(alphabet.length)]));
    for (let round = 0; round < 400; round++) {
      const disk = make();
      const buffer = make();
      const changes = lineChanges(disk, buffer);
      const d = lines(disk.join('\n'));
      const b = lines(buffer.join('\n'));
      const edits = hunkEdits(changes, d, b);
      const got = apply(b.text, edits);
      if (got !== d.text) throw new Error(JSON.stringify({ disk, buffer, changes, edits, got }));
      // Accepting hunks one by one, always recomputing, converges on the disk text (each accept lowers the edit distance).
      let current = b.text;
      for (let step = 0; step < 30; step++) {
        const remaining = lineChanges(disk, split(current));
        if (remaining.length === 0) break;
        const pick = req(remaining[random(remaining.length)]);
        const next = apply(current, [hunkEdit(pick, d, lines(current))]);
        current = next;
      }

      expect(current).toBe(d.text);
    }
  });
});

describe('navigation helpers', () => {
  const changes: LineChange[] = [
    { originalStartLineNumber: 2, originalEndLineNumber: 2, modifiedStartLineNumber: 2, modifiedEndLineNumber: 3 },
    { originalStartLineNumber: 6, originalEndLineNumber: 7, modifiedStartLineNumber: 5, modifiedEndLineNumber: 0 },
    { originalStartLineNumber: 0, originalEndLineNumber: 0, modifiedStartLineNumber: 9, modifiedEndLineNumber: 9 },
  ];

  it('shows a hunk at its first buffer line, or the line a disk-only block follows', () => {
    expect(hunkLine(req(changes[0]))).toBe(2);
    expect(hunkLine(req(changes[1]))).toBe(5);
    expect(hunkLine({ originalStartLineNumber: 1, originalEndLineNumber: 2, modifiedStartLineNumber: 0, modifiedEndLineNumber: 0 })).toBe(1);
  });

  it('finds the hunk of a line: covering, else the next one, else the last', () => {
    expect(hunkAtLine(changes, 3)).toBe(0);
    expect(hunkAtLine(changes, 4)).toBe(1);
    expect(hunkAtLine(changes, 9)).toBe(2);
    expect(hunkAtLine(changes, 40)).toBe(2);
    expect(hunkAtLine(changes, 1)).toBe(0);
    expect(hunkAtLine([], 1)).toBe(-1);
  });

  it('steps with wrap-around and handles no hunks', () => {
    expect(stepHunk(-1, 3, 'next')).toBe(0);
    expect(stepHunk(-1, 3, 'previous')).toBe(2);
    expect(stepHunk(2, 3, 'next')).toBe(0);
    expect(stepHunk(0, 3, 'previous')).toBe(2);
    expect(stepHunk(1, 3, 'next')).toBe(2);
    expect(stepHunk(0, 0, 'next')).toBe(-1);
  });

  it('words the status caption', () => {
    expect(hunkCaption(-1, 0)).toBe('No differences');
    expect(hunkCaption(1, 5)).toBe('Change 2 of 5');
    expect(hunkCaption(-1, 5)).toBe('Change 1 of 5');
  });
});
