import { describe, expect, it } from 'vitest';
import { TableBuilder, type TableRequest } from '../../../src/csv/table';

function request(text: string, over: Partial<TableRequest> = {}): TableRequest {
  return { id: 1, text, format: 'csv', headerRow: true, sort: null, limit: 1000, locale: 'en', ...over };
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
    const r = new TableBuilder().build(request(text, { sort: { column: 0, direction: 'desc' }, limit: 3 }));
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
    expect(new TableBuilder().build(request('h\n1\n2', { limit: 0 }))).toMatchObject({ rows: [], truncated: true, totalRows: 2 });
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
    const r = new TableBuilder().build(request(text, { sort: { column: 3, direction: 'asc' }, limit: 2000 }));
    const ms = performance.now() - t0;
    console.log(`[csv] ${String(Math.round(text.length / 1024))} KB, ${String(r.totalRows)} rows: parse ${String(r.parseMs)} ms, sort ${String(r.sortMs)} ms, total ${String(Math.round(ms))} ms (node)`);
    expect(r.totalRows).toBe(100_000);
    expect(r.rows).toHaveLength(2000);
    expect(ms).toBeLessThan(10_000);
  });
});
