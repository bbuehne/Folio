import { describe, expect, it } from 'vitest';
import { DEFAULT_TABLE_LIMITS, shownSize, TableBuilder, type TableRequest, type TableResponse } from '../../../src/csv/table';

function request(text: string, over: Partial<TableRequest> = {}): TableRequest {
  return { id: 1, text, format: 'csv', headerRow: true, sort: null, limits: DEFAULT_TABLE_LIMITS, locale: 'en', ...over };
}

const SAMPLE = 'id,name,score\n1,"Smith, J",88\n2,Alice,95\n3,"multi\nline",72\n';

describe('TableBuilder', () => {
  it('splits header and data rows and reports sizes', () => {
    const r = new TableBuilder().build(request(SAMPLE));
    expect(r.header).toEqual(['id', 'name', 'score']);
    expect(r.headerLines).toEqual([1, 1]);
    expect(r.totalRows).toBe(3);
    expect(r.columns).toBe(3);
    expect(r.rows[2]).toEqual(['3', 'multi\nline', '72']);
    expect(r.ragged).toBe(false);
    expect(r.numeric).toEqual([true, false, true]);
    expect(r.truncated).toBe(false);
    expect(r.delimiter).toBe(',');
  });

  it('maps rows to source lines, multi-line fields spanning lines', () => {
    const r = new TableBuilder().build(request(SAMPLE));
    expect(r.startLines).toEqual([2, 3, 4]);
    expect(r.endLines).toEqual([2, 3, 5]);
    expect(r.lineCount).toBe(6);
  });

  it('can treat the first row as data', () => {
    const r = new TableBuilder().build(request(SAMPLE, { headerRow: false }));
    expect(r.header).toBeNull();
    expect(r.headerLines).toBeNull();
    expect(r.totalRows).toBe(4);
    expect(r.startLines[0]).toBe(1);
    expect(r.numeric[0]).toBe(false); // 'id' is text
  });

  it('sorts without changing the line mapping of each row', () => {
    const r = new TableBuilder().build(request(SAMPLE, { sort: { column: 2, direction: 'desc' } }));
    expect(r.rows.map((x) => x[0])).toEqual(['2', '1', '3']);
    expect(r.startLines).toEqual([3, 2, 4]);
    expect(r.endLines).toEqual([3, 2, 5]);
  });

  it('applies the sort before the row cap', () => {
    const text = `n\n${Array.from({ length: 50 }, (_, i) => String(i)).join('\n')}\n`;
    const r = new TableBuilder().build(request(text, { sort: { column: 0, direction: 'desc' }, limits: { ...DEFAULT_TABLE_LIMITS, rows: 3 } }));
    expect(r.rows.map((x) => x[0])).toEqual(['49', '48', '47']);
    expect(r.truncated).toBe(true);
    expect(r.totalRows).toBe(50);
  });

  it('ignores a sort column that does not exist', () => {
    const r = new TableBuilder().build(request(SAMPLE, { sort: { column: 9, direction: 'asc' } }));
    expect(r.rows.map((x) => x[0])).toEqual(['1', '2', '3']);
  });

  it('reports ragged rows and the widest record', () => {
    const r = new TableBuilder().build(request('a,b\n1\n1,2,3\n'));
    expect(r.ragged).toBe(true);
    expect(r.columns).toBe(3);
    expect(r.rows[0]).toEqual(['1']);
  });

  it('handles an empty file, a header-only file and a limit of zero', () => {
    const empty = new TableBuilder().build(request(''));
    expect(empty).toMatchObject({ rows: [], totalRows: 0, columns: 0, header: null, truncated: false });
    const headerOnly = new TableBuilder().build(request('a,b\n'));
    expect(headerOnly).toMatchObject({ rows: [], totalRows: 0, columns: 2, header: ['a', 'b'] });
    expect(new TableBuilder().build(request('h\n1\n2', { limits: { ...DEFAULT_TABLE_LIMITS, rows: 0 } }))).toMatchObject({ rows: [], truncated: true, totalRows: 2 });
  });

  it('parses TSV with tabs and no quoting', () => {
    const r = new TableBuilder().build(request('a\tb\n"x\t2', { format: 'tsv' }));
    expect(r.delimiter).toBe('\t');
    expect(r.rows).toEqual([['"x', '2']]);
  });

  it('serves a repeated text from its parse cache', () => {
    let ticks = 0;
    const builder = new TableBuilder(() => (ticks += 5));
    const first = builder.build(request(SAMPLE));
    const second = builder.build(request(SAMPLE, { sort: { column: 0, direction: 'desc' } }));
    expect(first.parseMs).toBeGreaterThan(0);
    expect(second.parseMs).toBe(0);
    const other = builder.build(request(`${SAMPLE}4,x,1\n`));
    expect(other.parseMs).toBeGreaterThan(0);
    expect(other.totalRows).toBe(4);
  });

  it('keeps HTML-looking cells as plain strings', () => {
    const r = new TableBuilder().build(request('h\n<img src=x onerror=alert(1)>\n'));
    expect(r.rows[0]).toEqual(['<img src=x onerror=alert(1)>']);
  });

  it('parses a large generated file within a sane time (measured, generous bound)', () => {
    const lines = ['id,name,city,score,notes'];
    for (let i = 0; i < 100_000; i++) lines.push(`${String(i)},"Name, ${String(i)}",City${String(i % 97)},${String((i * 7919) % 1000)},"note ""${String(i)}"""`);
    const text = lines.join('\r\n');
    const t0 = performance.now();
    const r = new TableBuilder().build(request(text, { sort: { column: 3, direction: 'asc' } }));
    const ms = performance.now() - t0;
    console.log(`[csv] ${String(Math.round(text.length / 1024))} KB, ${String(r.totalRows)} rows: parse ${String(r.parseMs)} ms, sort ${String(r.sortMs)} ms, total ${String(Math.round(ms))} ms (node)`);
    expect(r.totalRows).toBe(100_000);
    expect(r.rows).toHaveLength(2000);
    expect(ms).toBeLessThan(10_000);
  });

  const size = (r: TableResponse): number => r.rows.reduce((n, row) => n + row.length, 0);

  it('returns only the shown columns of one line with a million fields; the rest of the table is complete (ADR 0863)', () => {
    const text = `id,name\n1,Ann\n2${',7'.repeat(999_999)}\n3,Bob\n`;
    const r = new TableBuilder().build(request(text));
    expect(r).toMatchObject({ columns: 1_000_000, shownColumns: DEFAULT_TABLE_LIMITS.columns, totalRows: 3, ragged: true, truncated: false });
    expect(r.rows.map((row) => row.length)).toEqual([2, DEFAULT_TABLE_LIMITS.columns, 2]);
    expect(r.numeric).toHaveLength(DEFAULT_TABLE_LIMITS.columns);
    expect(r.numeric.slice(0, 3)).toEqual([true, false, true]);
    expect(r.header).toEqual(['id', 'name']);
  });

  it('cuts a header with a million names too', () => {
    const r = new TableBuilder().build(request(`${'h,'.repeat(1_000_000)}\n1,2\n`));
    expect(r.columns).toBe(1_000_001);
    expect(r.header).toHaveLength(DEFAULT_TABLE_LIMITS.columns);
  });

  it('a table of some hundreds of columns keeps every column; only the rows it starts with are fewer', () => {
    const line = Array.from({ length: 400 }, (_, c) => String(c)).join(',');
    const r = new TableBuilder().build(request(Array.from({ length: 1001 }, () => line).join('\n')));
    expect(r.shownColumns).toBe(400);
    expect(r.rows).toHaveLength(500);
    expect(size(r)).toBe(DEFAULT_TABLE_LIMITS.cells);
    expect(r).toMatchObject({ totalRows: 1000, truncated: true });
  });

  it('sorts all rows by a shown column before the cell limit applies', () => {
    const text = `${Array.from({ length: 50 }, (_, i) => `${String(i)},a,b,c`).join('\n')}\n`;
    const r = new TableBuilder().build(request(text, { headerRow: false, sort: { column: 0, direction: 'desc' }, limits: { rows: 100, columns: 2, cells: 6 } }));
    expect(r.rows).toEqual([['49', 'a'], ['48', 'a'], ['47', 'a']]);
    expect(r.startLines).toEqual([50, 49, 48]);
  });
});

describe('shownSize', () => {
  it('counts cells, not only rows and columns, and always leaves a row and a column', () => {
    expect(shownSize(DEFAULT_TABLE_LIMITS, 60_000, 5)).toEqual({ rows: 2000, columns: 5 });
    expect(shownSize(DEFAULT_TABLE_LIMITS, 60_000, 100)).toEqual({ rows: 2000, columns: 100 });
    expect(shownSize(DEFAULT_TABLE_LIMITS, 60_000, 1_000_000)).toEqual({ rows: 200, columns: 1000 });
    expect(shownSize({ rows: 10, columns: 50, cells: 20 }, 60, 100)).toEqual({ rows: 1, columns: 50 });
    expect(shownSize({ rows: 10, columns: 0, cells: 0 }, 60, 100)).toEqual({ rows: 1, columns: 1 });
    expect(shownSize(DEFAULT_TABLE_LIMITS, 0, 0)).toEqual({ rows: 0, columns: 0 });
  });
});
