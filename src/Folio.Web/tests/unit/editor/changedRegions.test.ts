// Pure logic of the changed-region highlight (folio-e33.7, ADR 0353, 0355, 0357).
import { describe, expect, it } from 'vitest';
import type { TextRange } from '../../../src/bridge/protocol';
import { changedLineRanges, intersectsLines, mapLineThroughEdits } from '../../../src/editor/changedRegions';

const range = (startLine: number, startColumn: number, endLine: number, endColumn: number): TextRange => ({ startLine, startColumn, endLine, endColumn });

describe('changedLineRanges', () => {
  it('turns a single-line range into that line', () => {
    expect(changedLineRanges([range(4, 2, 4, 9)], 10)).toEqual([{ start: 4, end: 4 }]);
  });

  it('keeps every line of a multi-line range, but not the line a range ending at column 1 stops before', () => {
    expect(changedLineRanges([range(3, 1, 6, 5)], 10)).toEqual([{ start: 3, end: 6 }]);
    expect(changedLineRanges([range(3, 1, 6, 1)], 10)).toEqual([{ start: 3, end: 5 }]);
  });

  it('marks the line of an empty range (a deletion) and clamps to the document', () => {
    expect(changedLineRanges([range(7, 3, 7, 3)], 10)).toEqual([{ start: 7, end: 7 }]);
    expect(changedLineRanges([range(12, 1, 12, 1)], 10)).toEqual([{ start: 10, end: 10 }]);
    expect(changedLineRanges([range(0, 1, 0, 1)], 10)).toEqual([{ start: 1, end: 1 }]);
  });

  it('sorts and merges overlapping and adjacent runs, and keeps separated ones apart', () => {
    const merged = changedLineRanges([range(9, 1, 9, 4), range(2, 1, 3, 4), range(4, 1, 4, 2), range(3, 2, 3, 3)], 20);
    expect(merged).toEqual([
      { start: 2, end: 4 },
      { start: 9, end: 9 },
    ]);
  });

  it('answers nothing for no ranges and a sane line for an empty document', () => {
    expect(changedLineRanges([], 5)).toEqual([]);
    expect(changedLineRanges([range(1, 1, 1, 1)], 0)).toEqual([{ start: 1, end: 1 }]);
  });
});

describe('intersectsLines', () => {
  const runs = [
    { start: 3, end: 5 },
    { start: 10, end: 10 },
  ];

  it.each([
    [1, 2, false],
    [2, 3, true],
    [4, 4, true],
    [5, 9, true],
    [6, 9, false],
    [9, 12, true],
    [11, 40, false],
    [10, 10, true],
  ])('block lines %i..%i -> %s', (start, end, expected) => {
    expect(intersectsLines(runs, start, end)).toBe(expected);
  });

  it('treats a block whose end is before its start as one line, and no runs as no match', () => {
    expect(intersectsLines(runs, 10, 3)).toBe(true);
    expect(intersectsLines([], 1, 100)).toBe(false);
  });
});

describe('mapLineThroughEdits', () => {
  const e = (startLine: number, startColumn: number, endLine: number, endColumn: number, text: string): { range: TextRange; text: string } => ({ range: range(startLine, startColumn, endLine, endColumn), text });

  it('leaves lines above every edit alone', () => {
    expect(mapLineThroughEdits(2, [e(5, 1, 5, 3, 'a\nb\nc')])).toEqual({ line: 2, exact: true });
  });

  it('moves lines below an edit by the lines it added or removed, whatever the order of the edits', () => {
    expect(mapLineThroughEdits(10, [e(2, 1, 2, 4, 'x\ny\nz')])).toEqual({ line: 12, exact: true });
    expect(mapLineThroughEdits(10, [e(3, 1, 6, 1, '')])).toEqual({ line: 7, exact: true });
    expect(mapLineThroughEdits(10, [e(8, 1, 8, 2, 'p\nq'), e(2, 1, 2, 4, 'x\ny\nz'), e(4, 1, 5, 1, '')])).toEqual({ line: 12, exact: true });
  });

  it('counts \\r\\n and lone \\r once each', () => {
    expect(mapLineThroughEdits(9, [e(1, 1, 1, 2, 'a\r\nb\rc\nd')])).toEqual({ line: 12, exact: true });
  });

  it('collapses a line an edit replaced onto the edit\'s first line, without an exact offset', () => {
    expect(mapLineThroughEdits(4, [e(2, 1, 6, 2, 'X')])).toEqual({ line: 2, exact: false });
    expect(mapLineThroughEdits(6, [e(2, 1, 6, 2, 'X')])).toEqual({ line: 2, exact: false });
    // Earlier edits still shift the collapsed position.
    expect(mapLineThroughEdits(8, [e(1, 1, 1, 1, 'a\nb\n'), e(5, 1, 9, 1, 'X')])).toEqual({ line: 7, exact: false });
  });

  it('keeps a line an edit changes in place, exact when its start is untouched', () => {
    expect(mapLineThroughEdits(4, [e(4, 3, 4, 5, 'zz')])).toEqual({ line: 4, exact: true });
    expect(mapLineThroughEdits(4, [e(4, 1, 4, 5, 'zz')])).toEqual({ line: 4, exact: true });
    expect(mapLineThroughEdits(4, [e(4, 3, 6, 2, 'zz')])).toEqual({ line: 4, exact: true });
    expect(mapLineThroughEdits(4, [e(4, 1, 6, 2, 'zz')])).toEqual({ line: 4, exact: false });
    expect(mapLineThroughEdits(4, [e(4, 1, 4, 1, 'new\n')])).toEqual({ line: 4, exact: false });
  });

  it('is the identity without edits', () => {
    expect(mapLineThroughEdits(7, [])).toEqual({ line: 7, exact: true });
  });
});
