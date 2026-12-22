import { describe, expect, it } from 'vitest';
import { createCollator, isNumericColumn, numericColumns, nextSort, parseNumber, sortedOrder } from '../../../src/csv/sort';

const col = (values: string[]): string[][] => values.map((v) => [v]);
const sorted = (values: string[], direction: 'asc' | 'desc'): string[] => sortedOrder(col(values), { column: 0, direction }, createCollator('en')).map((i) => values[i] ?? '');

describe('numbers', () => {
  it('recognises plain decimal numbers only', () => {
    expect(['0', '-1', '+2.5', '.5', '5.', '1e3', '1E-3', ' 7 '].map(parseNumber)).toEqual([0, -1, 2.5, 0.5, 5, 1000, 0.001, 7]);
    for (const bad of ['', 'abc', '1,000', '$5', '5%', '1e', '0x10', 'NaN', 'Infinity', '1e999', '1 2']) expect(parseNumber(bad)).toBeUndefined();
  });

  it('calls a column numeric when every non-blank cell is a number', () => {
    expect(isNumericColumn(['1', '', '2.5'])).toBe(true);
    expect(isNumericColumn(['1', 'x'])).toBe(false);
    expect(isNumericColumn(['', ' '])).toBe(false);
  });
});

describe('numericColumns', () => {
  it('says the same as isNumericColumn for every column, with short rows and blank cells', () => {
    const rows = [['1', 'a', '', ' '], ['2'], ['', '3', '4e2', ''], ['-1.5', '2', '7', '', '9', 'cut off']];
    const expected = [0, 1, 2, 3, 4].map((c) => isNumericColumn(rows.map((r) => r[c] ?? '')));
    expect(numericColumns(rows, 5)).toEqual(expected);
    expect(expected).toEqual([true, false, true, false, true]);
    expect(numericColumns([], 2)).toEqual([false, false]);
  });
});

describe('sortedOrder', () => {
  it('sorts numeric columns by value, not as text', () => {
    expect(sorted(['10', '9', '100', '-5', '2.5'], 'asc')).toEqual(['-5', '2.5', '9', '10', '100']);
    expect(sorted(['10', '9', '100', '-5', '2.5'], 'desc')).toEqual(['100', '10', '9', '2.5', '-5']);
  });

  it('sorts mixed columns as locale-aware natural text', () => {
    expect(sorted(['item10', 'item2', 'Item1', 'banana', 'Apple'], 'asc')).toEqual(['Apple', 'banana', 'Item1', 'item2', 'item10']);
    // numbers inside a text column compare with numeric collation, which is still a total order
    expect(sorted(['b', '10', '9', 'a'], 'asc')).toEqual(['9', '10', 'a', 'b']);
  });

  it('is locale-aware', () => {
    expect(sorted(['z', 'ä', 'a'], 'asc')).toEqual(['a', 'ä', 'z']);
  });

  it('puts blank cells last in both directions', () => {
    expect(sorted(['b', '', 'a', ' '], 'asc')).toEqual(['a', 'b', '', ' ']);
    expect(sorted(['b', '', 'a', ' '], 'desc')).toEqual(['b', 'a', '', ' ']);
    expect(sorted(['3', '', '1'], 'desc')).toEqual(['3', '1', '']);
  });

  it('is stable in both directions', () => {
    const rows = [['x', '1'], ['y', '1'], ['z', '0'], ['w', '1']];
    expect(sortedOrder(rows, { column: 1, direction: 'asc' })).toEqual([2, 0, 1, 3]);
    expect(sortedOrder(rows, { column: 1, direction: 'desc' })).toEqual([0, 1, 3, 2]);
  });

  it('reads short rows as blank', () => {
    expect(sortedOrder([['a', '2'], ['b'], ['c', '1']], { column: 1, direction: 'asc' })).toEqual([2, 0, 1]);
  });

  it('does not modify its input', () => {
    const rows = col(['b', 'a']);
    sortedOrder(rows, { column: 0, direction: 'asc' });
    expect(rows).toEqual([['b'], ['a']]);
  });
});

describe('nextSort', () => {
  it('cycles ascending, descending, none, and restarts on another column', () => {
    const a = nextSort(null, 1);
    expect(a).toEqual({ column: 1, direction: 'asc' });
    const d = nextSort(a, 1);
    expect(d).toEqual({ column: 1, direction: 'desc' });
    expect(nextSort(d, 1)).toBeNull();
    expect(nextSort(d, 2)).toEqual({ column: 2, direction: 'asc' });
  });
});
