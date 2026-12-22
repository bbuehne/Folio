import { describe, expect, it, vi } from 'vitest';
import { DEFAULT_TABLE_LIMITS, TableBuilder, type TableLimits, type TableRequest } from '../../../src/csv/table';
import { TableView } from '../../../src/csv/tableView';

function setup(limits?: TableLimits): { view: TableView; changed: ReturnType<typeof vi.fn>; render: (text: string, over?: Partial<TableRequest>, docId?: string) => void; root: HTMLElement } {
  document.body.replaceChildren();
  const changed = vi.fn();
  const view = new TableView(document, { changed }, limits);
  document.body.append(view.element);
  const builder = new TableBuilder();
  const render = (text: string, over: Partial<TableRequest> = {}, docId = 'd1'): void => {
    const o = view.optionsFor(docId);
    view.apply(docId, builder.build({ id: 1, text, format: 'csv', headerRow: o.headerRow, sort: o.sort, limits: o.limits, locale: 'en', ...over }));
  };

  return { view, changed, render, root: view.element };
}

const cells = (root: HTMLElement): string[][] => [...root.querySelectorAll('tbody tr')].map((tr) => [...tr.querySelectorAll('td')].map((td) => td.textContent));
const heads = (root: HTMLElement): string[] => [...root.querySelectorAll('thead button')].map((b) => b.textContent);

describe('TableView', () => {
  it('shows header, rows and a summary', () => {
    const { render, root } = setup();
    render('id,name\n1,Ann\n2,Bob\n');
    expect(root.hidden).toBe(false);
    expect(heads(root)).toEqual(['id', 'name']);
    expect(cells(root)).toEqual([['1', 'Ann'], ['2', 'Bob']]);
    expect(root.querySelector('.folio-csv-summary')?.textContent).toBe('2 rows, 2 columns, delimiter: comma');
    expect([...root.querySelectorAll('tbody tr')].map((tr) => (tr as HTMLElement).dataset['sourceStart'])).toEqual(['2', '3']);
    expect(root.querySelector('thead tr')?.hasAttribute('data-source-start')).toBe(false); // a sticky header must not feed the scroll map
  });

  it('inserts cells as text, never as HTML', () => {
    const { render, root } = setup();
    render('h\n<img src=x onerror="window.__pwned=1">\n<b>bold</b>\n');
    expect(root.querySelector('img, b')).toBeNull();
    expect(cells(root)).toEqual([['<img src=x onerror="window.__pwned=1">'], ['<b>bold</b>']]);
    expect(Reflect.get(window, '__pwned')).toBeUndefined();
  });

  it('names columns A, B, C without a header row and for blank header cells', () => {
    const { render, root } = setup();
    render('x,,z\n1,2,3');
    expect(heads(root)).toEqual(['x', 'B', 'z']);
    const toggle = root.querySelector('[data-folio-csv-header-toggle]') as HTMLInputElement;
    toggle.checked = false;
    toggle.dispatchEvent(new Event('change'));
    render('x,,z\n1,2,3');
    expect(heads(root)).toEqual(['A', 'B', 'C']);
    expect(cells(root)).toHaveLength(2);
  });

  it('pads ragged rows and marks the missing cells', () => {
    const { render, root } = setup();
    render('a,b,c\n1\n1,2,3,4\n');
    expect(cells(root)).toEqual([['1', '', '', ''], ['1', '2', '3', '4']]);
    expect(root.querySelectorAll('td.folio-csv-missing')).toHaveLength(3);
    expect(root.querySelector('.folio-csv-summary')?.textContent).toContain('rows have different numbers of fields');
    expect(heads(root)).toEqual(['a', 'b', 'c', 'D']);
  });

  it('right-aligns numeric columns', () => {
    const { render, root } = setup();
    render('n,s\n1,a\n20,b\n');
    expect(root.querySelectorAll('td.folio-csv-num')).toHaveLength(2);
  });

  it('cycles the sort on header clicks and asks the owner to render', () => {
    const { render, root, view, changed } = setup();
    render('n\n3\n1\n2\n');
    const click = (): void => {
      (root.querySelector('thead button') as HTMLButtonElement).click();
    };
    click();
    expect(view.optionsFor('d1').sort).toEqual({ column: 0, direction: 'asc' });
    expect(view.sorted).toBe(true);
    render('n\n3\n1\n2\n');
    expect(cells(root)).toEqual([['1'], ['2'], ['3']]);
    expect(root.querySelector('thead th[aria-sort]:not([aria-sort="none"])')?.getAttribute('aria-sort')).toBe('ascending');
    click();
    render('n\n3\n1\n2\n');
    expect(cells(root)).toEqual([['3'], ['2'], ['1']]);
    click();
    expect(view.optionsFor('d1').sort).toBeNull();
    expect(view.sorted).toBe(false);
    expect(changed).toHaveBeenCalledTimes(3);
  });

  it('keeps view options per document', () => {
    const { render, root, view } = setup();
    render('n\n2\n1\n', {}, 'a');
    (root.querySelector('thead button') as HTMLButtonElement).click();
    expect(view.optionsFor('a').sort).not.toBeNull();
    expect(view.optionsFor('b').sort).toBeNull();
  });

  it('toggles the header row', () => {
    const { render, root, view, changed } = setup();
    render('a,b\n1,2');
    const toggle = root.querySelector('[data-folio-csv-header-toggle]') as HTMLInputElement;
    expect(toggle.checked).toBe(true);
    toggle.checked = false;
    toggle.dispatchEvent(new Event('change'));
    expect(view.optionsFor('d1').headerRow).toBe(false);
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('caps the rows, says so and shows more on request', () => {
    const { render, root, view, changed } = setup();
    const text = `n\n${Array.from({ length: 30 }, (_, i) => String(i)).join('\n')}`;
    render(text, { limits: { ...DEFAULT_TABLE_LIMITS, rows: 10 } });
    expect(cells(root)).toHaveLength(10);
    const more = root.querySelector('.folio-csv-more') as HTMLElement;
    expect(more.hidden).toBe(false);
    expect(more.textContent).toContain('Showing the first 10 of 30 rows.');
    const before = view.optionsFor('d1').limits.rows;
    (more.querySelector('button') as HTMLButtonElement).click();
    expect(view.optionsFor('d1').limits.rows).toBeGreaterThan(before);
    expect(changed).toHaveBeenCalled();
    render(text, { limits: { ...DEFAULT_TABLE_LIMITS, rows: 100 } });
    expect(cells(root)).toHaveLength(30);
    expect(more.hidden).toBe(true);
  });

  it('one very long line does not make the table huge: it says how many columns are shown and offers more (ADR 0863)', () => {
    const { render, root, view, changed } = setup();
    const text = `id,name\n1,Ann\n2${',x'.repeat(2499)}\n3,Bob\n`;
    render(text);
    const summary = root.querySelector('.folio-csv-summary') as HTMLElement;
    const more = root.querySelector('[data-folio-csv-more-columns]') as HTMLButtonElement;
    expect(summary.textContent).toContain('3 rows, 2,500 columns, showing the first 1,000 columns');
    expect(more.hidden).toBe(false);
    expect(more.textContent).toBe('Show 1,000 more columns');
    expect(heads(root)).toHaveLength(1000);
    expect(root.querySelectorAll('tbody td')).toHaveLength(3000);
    expect(cells(root).map((r) => r[1])).toEqual(['Ann', 'x', 'Bob']); // every row is there
    more.click();
    more.click();
    expect(changed).toHaveBeenCalledTimes(2);
    expect(view.optionsFor('other').limits.columns).toBe(1000); // per document
    render(text);
    expect(heads(root)).toHaveLength(2500);
    expect(summary.textContent).not.toContain('showing');
    expect(more.hidden).toBe(true);
  });

  it('a table wide enough to reach the cell limit starts with fewer rows; more columns keep the rows, more rows add rows', () => {
    const { render, root } = setup({ rows: 2000, columns: 4, cells: 12 });
    const text = Array.from({ length: 11 }, (_, r) => Array.from({ length: 5 }, (_c, c) => `r${String(r)}c${String(c)}`).join(',')).join('\n');
    const more = root.querySelector('.folio-csv-more') as HTMLElement;
    const columns = root.querySelector('[data-folio-csv-more-columns]') as HTMLButtonElement;
    render(text);
    expect(cells(root)).toEqual([1, 2, 3].map((r) => [0, 1, 2, 3].map((c) => `r${String(r)}c${String(c)}`)));
    expect(more.textContent).toBe('Showing the first 3 of 10 rows. Show 7 more');
    expect(columns.textContent).toBe('Show 1 more column');
    columns.click();
    render(text);
    expect(heads(root)).toHaveLength(5);
    expect(cells(root)).toHaveLength(10);
    expect(more.hidden).toBe(true);
  });

  it('a sort by a column applies to the whole table, not only to the rows shown', () => {
    const { render, root, view } = setup({ rows: 2000, columns: 2, cells: 4 });
    const text = 'a,b,c\n1,x,3\n9,y,3\n5,z,3\n';
    render(text);
    expect(cells(root)).toEqual([['1', 'x'], ['9', 'y']]);
    const button = root.querySelector('thead button') as HTMLButtonElement;
    button.click();
    button.click();
    expect(view.optionsFor('d1').sort).toEqual({ column: 0, direction: 'desc' });
    render(text);
    expect(cells(root)).toEqual([['9', 'y'], ['5', 'z']]);
  });

  it('patches rows by index: untouched rows keep their elements', () => {
    const { render, root } = setup();
    render('n\na\nb\nc\n');
    const before = [...root.querySelectorAll('tbody tr')];
    render('n\na\nB\nc\n');
    const after = [...root.querySelectorAll('tbody tr')];
    expect(after.every((tr, i) => tr === before[i])).toBe(true);
    expect(cells(root)).toEqual([['a'], ['B'], ['c']]);
    render('n\na\nB\n');
    expect(root.querySelectorAll('tbody tr')).toHaveLength(2);
    render('n\na\nB\nx\ny\n');
    expect(cells(root)).toEqual([['a'], ['B'], ['x'], ['y']]);
  });

  it('keeps the header button element across renders (keyboard focus survives)', () => {
    const { render, root } = setup();
    render('a,b\n1,2');
    const button = root.querySelector('thead button');
    render('a,b\n1,3');
    expect(root.querySelector('thead button')).toBe(button);
  });

  it('handles an empty file and clears', () => {
    const { render, root, view } = setup();
    render('');
    expect(root.querySelector('.folio-csv-summary')?.textContent).toContain('No data');
    expect((root.querySelector('table') as HTMLElement).hidden).toBe(true);
    view.clear();
    expect(root.hidden).toBe(true);
  });
});
