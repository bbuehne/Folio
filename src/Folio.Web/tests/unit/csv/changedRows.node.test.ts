import { describe, expect, it } from 'vitest';
import { changedRowIndexes, headerChanged } from '../../../src/csv/changedRows';
import { DEFAULT_TABLE_LIMITS, TableBuilder } from '../../../src/csv/table';

describe('changedRowIndexes', () => {
  it('marks rows whose lines share a line with a run, by source line', () => {
    // Rows at lines 2, 3, 4-5 (a quoted multi-line record), 6.
    const starts = [2, 3, 4, 6];
    const ends = [2, 3, 5, 6];
    expect(changedRowIndexes(starts, ends, [{ start: 3, end: 3 }])).toEqual([1]);
    expect(changedRowIndexes(starts, ends, [{ start: 5, end: 5 }])).toEqual([2]); // the second line of a record marks the record
    expect(changedRowIndexes(starts, ends, [{ start: 2, end: 3 }, { start: 6, end: 9 }])).toEqual([0, 1, 3]);
    expect(changedRowIndexes(starts, ends, [{ start: 1, end: 1 }])).toEqual([]); // the header line is not a body row
    expect(changedRowIndexes(starts, ends, [{ start: 7, end: 9 }])).toEqual([]);
    expect(changedRowIndexes(starts, ends, [])).toEqual([]);
  });

  it('follows the source lines when the display order is sorted, not the row index', () => {
    const builder = new TableBuilder();
    const text = 'n\n30\n10\n20\n'; // lines 2, 3, 4
    const response = builder.build({ id: 1, text, format: 'csv', headerRow: true, sort: { column: 0, direction: 'asc' }, limits: { ...DEFAULT_TABLE_LIMITS, rows: 100 }, locale: 'en' });
    expect(response.rows.map((r) => r[0])).toEqual(['10', '20', '30']);
    // Line 2 (the value 30) changed: it is the last row on screen.
    expect(changedRowIndexes(response.startLines, response.endLines, [{ start: 2, end: 2 }])).toEqual([2]);
    // Line 4 (the value 20): the middle one.
    expect(changedRowIndexes(response.startLines, response.endLines, [{ start: 4, end: 4 }])).toEqual([1]);
  });

  it('marks nothing for rows beyond the page limit (they are not shown)', () => {
    const builder = new TableBuilder();
    const text = 'n\n1\n2\n3\n4\n';
    const response = builder.build({ id: 1, text, format: 'csv', headerRow: true, sort: null, limits: { ...DEFAULT_TABLE_LIMITS, rows: 2 }, locale: 'en' });
    expect(response.rows).toHaveLength(2);
    expect(changedRowIndexes(response.startLines, response.endLines, [{ start: 5, end: 5 }])).toEqual([]);
  });
});

describe('headerChanged', () => {
  it('is true only when the header record shares a changed line', () => {
    expect(headerChanged([1, 1], [{ start: 1, end: 1 }])).toBe(true);
    expect(headerChanged([1, 2], [{ start: 2, end: 4 }])).toBe(true);
    expect(headerChanged([1, 1], [{ start: 2, end: 4 }])).toBe(false);
    expect(headerChanged(null, [{ start: 1, end: 4 }])).toBe(false);
  });
});
