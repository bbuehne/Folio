import { describe, expect, it } from 'vitest';
import { displayWidth, findTable, parseDelimiterRow, planFormatTable, splitRow } from '../../../src/markdown/table';
import { applyEdits, parse, render, source } from './editingHarness';

/** Formats the table around the marked caret; returns the whole marked result, or undefined outside a table. */
function format(marked: string): string | undefined {
  const doc = parse(marked);
  const plan = planFormatTable(source(doc.text), doc.selections);
  return plan === undefined ? undefined : render(doc.text, plan);
}

describe('splitRow', () => {
  it('handles optional outer pipes and trims cells', () => {
    expect(splitRow('| a | b |')).toEqual(['a', 'b']);
    expect(splitRow('a | b')).toEqual(['a', 'b']);
    expect(splitRow('  | a | b  ')).toEqual(['a', 'b']);
    expect(splitRow('| a | |')).toEqual(['a', '']);
  });

  it('does not split on escaped pipes', () => {
    expect(splitRow('| a \\| b | c |')).toEqual(['a \\| b', 'c']);
    expect(splitRow('| a \\\\| b |')).toEqual(['a \\\\', 'b']);
    expect(splitRow('| `x \\| y` | z |')).toEqual(['`x \\| y`', 'z']);
  });
});

describe('parseDelimiterRow', () => {
  it('reads alignments', () => {
    expect(parseDelimiterRow('| --- | :--- | ---: | :-: |')).toEqual(['none', 'left', 'right', 'center']);
  });

  it('rejects rows that are not delimiter rows', () => {
    expect(parseDelimiterRow('| a | b |')).toBeUndefined();
    expect(parseDelimiterRow('| -- x |')).toBeUndefined();
    expect(parseDelimiterRow('plain text')).toBeUndefined();
  });
});

describe('displayWidth', () => {
  it('counts ASCII as 1, CJK and fullwidth as 2, marks and joiners as 0', () => {
    expect(displayWidth('abc')).toBe(3);
    expect(displayWidth('日本語')).toBe(6);
    expect(displayWidth('Ａ')).toBe(2);
    expect(displayWidth('é')).toBe(1);
    expect(displayWidth('한글')).toBe(4);
  });

  it('counts an emoji as 2 and a joined sequence or flag as one emoji', () => {
    expect(displayWidth('😀')).toBe(2);
    expect(displayWidth('👨‍👩‍👧')).toBe(2);
    expect(displayWidth('🇩🇪')).toBe(2);
    expect(displayWidth('a😀b')).toBe(4);
  });
});

describe('findTable', () => {
  it('finds the block from header to the last pipe line', () => {
    const doc = parse('text\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\nafter');
    const table = findTable(source(doc.text), 5);
    expect(table).toEqual({ firstLine: 3, lastLine: 5, delimiterLine: 4 });
  });

  it('returns nothing outside a table or for a pipe line without a delimiter row', () => {
    const src = source('a | b\nplain\n\n| x | y |\n| 1 | 2 |');
    expect(findTable(src, 2)).toBeUndefined();
    expect(findTable(src, 1)).toBeUndefined();
    expect(findTable(src, 5)).toBeUndefined();
  });

  it('stops at the first line without a pipe and leaves that line alone', () => {
    const doc = parse('| a |\n|---|\n| 1 |\nnot a row');
    expect(findTable(source(doc.text), 1)).toEqual({ firstLine: 1, lastLine: 3, delimiterLine: 2 });
  });
});

describe('planFormatTable', () => {
  it('aligns the pipes and fills the delimiter row', () => {
    const out = format('| Name | Qty |\n|-|-|\n| apple | 3 |¦\n| fig | 12 |');
    expect(out).toBe('| Name  | Qty |\n| ----- | --- |\n| apple | 3¦   |\n| fig   | 12  |');
  });

  it('respects the alignment row', () => {
    const out = format('|a|b|c|d|\n|:--|--:|:-:|---|\n|1|2|3|4|¦');
    // A caret after the last pipe goes to the end of the last cell's text.
    expect(out).toBe(['| a   |   b |  c  | d   |', '| :-- | --: | :-: | --- |', '| 1   |   2 |  3  | 4¦   |'].join('\n'));
  });

  it('keeps the caret in the same cell at the same offset', () => {
    expect(format('| ab | c |\n|---|---|\n| xy¦z | 1 |')).toBe('| ab  | c   |\n| --- | --- |\n| xy¦z | 1   |');
    expect(format('|a|b|\n|-|-|\n|1|2¦|')).toBe('| a   | b   |\n| --- | --- |\n| 1   | 2¦   |');
  });

  it('measures CJK and emoji with the width rule', () => {
    const out = format('| 名前 | x |\n|--|--|\n| ab | 😀 |¦') as string;
    const lines = out.replace('¦', '').split('\n');
    expect(lines[0]).toBe('| 名前 | x   |');
    expect(lines[2]).toBe('| ab   | 😀  |');
  });

  it('keeps escaped pipes inside their cell', () => {
    const out = format('| a | b |\n|--|--|\n| x \\| y | z |¦') as string;
    expect(out.replace('¦', '')).toBe('| a      | b   |\n| ------ | --- |\n| x \\| y | z   |');
  });

  it('pads short rows and drops empty extra cells', () => {
    const out = format('| a | b |\n|--|--|\n| 1 |¦\n| 2 | 3 | |') as string;
    expect(out.replace('¦', '')).toBe('| a   | b   |\n| --- | --- |\n| 1   |     |\n| 2   | 3   |');
  });

  it('widens the table instead of losing a non-empty extra cell', () => {
    const out = format('| a |\n|--|\n| 1 | extra |¦') as string;
    expect(out.replace('¦', '')).toBe('| a   |       |\n| --- | ----- |\n| 1   | extra |');
  });

  it('keeps the indentation of the header row', () => {
    const out = format('  |a|b|\n  |-|-|\n  |1|2|¦') as string;
    expect(out.replace('¦', '')).toBe('  | a   | b   |\n  | --- | --- |\n  | 1   | 2   |');
  });

  it('accepts rows without outer pipes', () => {
    const out = format('a | b\n-|-\n1 | 2¦') as string;
    expect(out.replace('¦', '')).toBe('| a   | b   |\n| --- | --- |\n| 1   | 2   |');
  });

  it('is a no-op edit for an already formatted table', () => {
    const doc = parse('| a   | b   |\n| --- | --- |\n| 1   | 2   |¦');
    const plan = planFormatTable(source(doc.text), doc.selections);
    expect(plan?.edits).toEqual([]);
  });

  it('is idempotent', () => {
    const doc = parse('|a|bb|\n|:-:|--:|\n|1|22|¦');
    const first = planFormatTable(source(doc.text), doc.selections);
    const text = applyEdits(doc.text, first as NonNullable<typeof first>);
    const second = planFormatTable(source(text), [{ anchor: { line: 3, column: 1 }, active: { line: 3, column: 1 } }]);
    expect(second?.edits).toEqual([]);
  });

  it('leaves everything outside the table alone', () => {
    const out = format('# Title\n\ntext | with pipe\n\n| a |\n|-|\n| 1 |¦\n\nafter | pipe\n') as string;
    expect(out.replace('¦', '')).toBe('# Title\n\ntext | with pipe\n\n| a   |\n| --- |\n| 1   |\n\nafter | pipe\n');
  });

  it('returns nothing when the caret is not in a table', () => {
    expect(format('just ¦text')).toBeUndefined();
    expect(format('| a |\n|-|\n| 1 |\n\n¦after')).toBeUndefined();
  });
});
