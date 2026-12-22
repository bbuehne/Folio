/**
 * The table of the CSV/TSV view in the preview pane (folio-7aq.17, ADR 0251 to 0253): header row, sortable
 * column headers, a summary line, and as many rows, columns and cells as the limits allow, with buttons for more (ADR 0252,
 * 0863).
 *
 * Every cell is set with `textContent`; no HTML is ever parsed. The body is patched by row index: a row whose
 * cells are unchanged is left alone, a changed one gets its cell texts updated, so typing in Split mode does
 * not rebuild thousands of nodes and the scroll position and the focused header survive a re-render.
 *
 * View options (header toggle, sort, limits) are kept per document id in memory; they are view state, never
 * part of the document, and they are lost when the page reloads.
 */
import type { LineRange } from '../editor/changedRegions';
import { changedRowIndexes, headerChanged } from './changedRows';
import { columnLabel } from './parse';
import { nextSort, type SortSpec } from './sort';
import { CELL_LIMIT_STEP, COLUMN_LIMIT_STEP, DEFAULT_TABLE_LIMITS, ROW_LIMIT_STEP, shownSize, type TableLimits, type TableResponse } from './table';

export interface ViewOptions {
  headerRow: boolean;
  sort: SortSpec | null;
  limits: TableLimits;
}

export interface TableViewHooks {
  /** A view option changed (header toggle, sort, more rows): the owner renders again. */
  readonly changed: () => void;
}

const DELIMITER_NAMES: Readonly<Record<string, string>> = { ',': 'comma', ';': 'semicolon', '\t': 'tab' };

function formatCount(n: number): string {
  return n.toLocaleString('en-US');
}

/** The limits after "Show more" rows. */
function moreRows(limits: TableLimits): TableLimits {
  return { ...limits, rows: limits.rows + ROW_LIMIT_STEP, cells: limits.cells + CELL_LIMIT_STEP };
}

/** The limits after "Show more columns": the cells grow too, so the rows shown stay. */
function moreColumns(limits: TableLimits): TableLimits {
  return { ...limits, columns: limits.columns + COLUMN_LIMIT_STEP, cells: limits.cells + CELL_LIMIT_STEP };
}

export class TableView {
  readonly element: HTMLElement;
  readonly #hooks: TableViewHooks;
  readonly #limits: TableLimits;
  readonly #toggle: HTMLInputElement;
  readonly #summary: HTMLElement;
  readonly #table: HTMLTableElement;
  readonly #headRow: HTMLTableRowElement;
  readonly #body: HTMLTableSectionElement;
  readonly #moreColumns: HTMLButtonElement;
  readonly #more: HTMLElement;
  readonly #moreText: HTMLElement;
  readonly #moreButton: HTMLButtonElement;
  readonly #states = new Map<string, ViewOptions>();
  #docId: string | undefined;
  #rows: HTMLTableRowElement[] = [];
  #startLines: readonly number[] = [];
  #endLines: readonly number[] = [];
  #headerLines: readonly [number, number] | null = null;

  /** `limits`: what a document starts with (tests pass small ones). */
  constructor(doc: Document, hooks: TableViewHooks, limits: TableLimits = DEFAULT_TABLE_LIMITS) {
    this.#hooks = hooks;
    this.#limits = limits;
    const el = (tag: string, className?: string): HTMLElement => {
      const e = doc.createElement(tag);
      if (className !== undefined) e.className = className;
      return e;
    };

    this.element = el('div', 'folio-csv');
    this.element.hidden = true;
    this.element.dataset['folioCsv'] = '';

    const bar = el('div', 'folio-csv-bar');
    const label = el('label', 'folio-csv-toggle') as HTMLLabelElement;
    this.#toggle = el('input') as HTMLInputElement;
    this.#toggle.type = 'checkbox';
    this.#toggle.checked = true;
    this.#toggle.dataset['folioCsvHeaderToggle'] = '';
    label.append(this.#toggle, doc.createTextNode(' First row is header'));
    this.#summary = el('span', 'folio-csv-summary');
    this.#summary.setAttribute('role', 'status');
    // At the top, next to the count it completes: in a table this wide the end of a row is far away.
    this.#moreColumns = el('button') as HTMLButtonElement;
    this.#moreColumns.type = 'button';
    this.#moreColumns.dataset['folioCsvMoreColumns'] = '';
    this.#moreColumns.hidden = true;
    bar.append(label, this.#summary, this.#moreColumns);

    this.#table = el('table', 'folio-csv-table') as HTMLTableElement;
    this.#table.setAttribute('aria-label', 'Table view of the file');
    const head = el('thead');
    this.#headRow = el('tr') as HTMLTableRowElement;
    head.append(this.#headRow);
    this.#body = el('tbody') as HTMLTableSectionElement;
    this.#table.append(head, this.#body);

    this.#more = el('div', 'folio-csv-more');
    this.#more.hidden = true;
    this.#moreText = el('span');
    this.#moreButton = el('button') as HTMLButtonElement;
    this.#moreButton.type = 'button';
    this.#more.append(this.#moreText, doc.createTextNode(' '), this.#moreButton);

    // The <table> is attached while rows are shown only, so a Markdown preview never sees a stray table.
    this.element.append(bar, this.#more);

    this.#toggle.addEventListener('change', () => {
      if (this.#docId === undefined) return;
      this.#state(this.#docId).headerRow = this.#toggle.checked;
      this.#hooks.changed();
    });
    this.#headRow.addEventListener('click', (e) => {
      const target = e.target;
      if (!(target instanceof Element) || this.#docId === undefined) return;
      const button = target.closest('button[data-col]');
      if (button === null) return;
      const state = this.#state(this.#docId);
      state.sort = nextSort(state.sort, Number(button.getAttribute('data-col')));
      this.#hooks.changed();
    });
    this.#moreButton.addEventListener('click', () => {
      if (this.#docId === undefined) return;
      const state = this.#state(this.#docId);
      state.limits = moreRows(state.limits);
      this.#hooks.changed();
    });
    this.#moreColumns.addEventListener('click', () => {
      if (this.#docId === undefined) return;
      const state = this.#state(this.#docId);
      state.limits = moreColumns(state.limits);
      this.#hooks.changed();
    });
  }

  #state(docId: string): ViewOptions {
    let s = this.#states.get(docId);
    if (s === undefined) {
      s = { headerRow: true, sort: null, limits: this.#limits };
      this.#states.set(docId, s);
    }

    return s;
  }

  /** The options the next render of `docId` asks the worker for. */
  optionsFor(docId: string): Readonly<ViewOptions> {
    return this.#state(docId);
  }

  /** True while the shown rows are not in source order (a sort is active); scroll sync is off then. */
  get sorted(): boolean {
    return this.#docId !== undefined && this.#state(this.#docId).sort !== null;
  }

  /** Empties and hides the table (document switch, notices). View options of documents are kept. */
  clear(): void {
    this.#docId = undefined;
    this.#body.replaceChildren();
    this.#headRow.replaceChildren();
    this.#rows = [];
    this.#startLines = [];
    this.#endLines = [];
    this.#headerLines = null;
    this.#table.remove();
    this.#more.hidden = true;
    this.element.hidden = true;
    delete this.element.dataset['folioCsvRows'];
  }

  /** Shows `response` for `docId`. */
  apply(docId: string, response: TableResponse): void {
    if (this.#docId !== docId) {
      this.#body.replaceChildren();
      this.#headRow.replaceChildren();
      this.#rows = [];
    }

    this.#docId = docId;
    this.#startLines = response.startLines;
    this.#endLines = response.endLines;
    this.#headerLines = response.headerLines;
    const state = this.#state(docId);
    if (this.#table.parentNode === null) this.element.insertBefore(this.#table, this.#more);
    this.#toggle.checked = state.headerRow;
    this.element.hidden = false;
    this.element.dataset['folioCsvRows'] = String(response.totalRows);
    this.element.dataset['folioCsvShown'] = String(response.rows.length);
    this.element.dataset['folioCsvColumns'] = String(response.shownColumns);

    const delimiterName = DELIMITER_NAMES[response.delimiter] ?? response.delimiter;
    const parts: string[] = [];
    if (response.columns === 0) parts.push('No data');
    else parts.push(`${formatCount(response.totalRows)} ${response.totalRows === 1 ? 'row' : 'rows'}`, `${formatCount(response.columns)} ${response.columns === 1 ? 'column' : 'columns'}`);
    const hiddenColumns = response.columns - response.shownColumns;
    if (hiddenColumns > 0) parts.push(`showing the first ${formatCount(response.shownColumns)} columns`);
    this.#moreColumns.hidden = hiddenColumns <= 0;
    if (hiddenColumns > 0) {
      const next = shownSize(moreColumns(state.limits), response.totalRows, response.columns).columns - response.shownColumns;
      this.#moreColumns.textContent = `Show ${formatCount(next)} more ${next === 1 ? 'column' : 'columns'}`;
    }

    parts.push(`delimiter: ${delimiterName}`);
    if (response.ragged) parts.push('rows have different numbers of fields');
    if (state.sort !== null) parts.push('sorted (view only; the file is not changed)');
    this.#summary.textContent = parts.join(', ');
    this.#table.hidden = response.columns === 0;

    this.#syncHeader(response, state);
    this.#syncBody(response);

    const hidden = response.totalRows - response.rows.length;
    this.#more.hidden = hidden <= 0;
    if (hidden > 0) {
      this.#moreText.textContent = `Showing the first ${formatCount(response.rows.length)} of ${formatCount(response.totalRows)} rows.`;
      const next = shownSize(moreRows(state.limits), response.totalRows, response.columns).rows - response.rows.length;
      this.#moreButton.textContent = `Show ${formatCount(next)} more`;
    }
  }

  /**
   * The rows (and the header row) of the shown table whose source lines share a line with `runs`, for the reload
   * highlight (ADR 0370). Rows not on the shown page do not exist in the DOM and are not marked. The caller adds and
   * removes the mark.
   */
  rowsChangedBy(runs: readonly LineRange[]): HTMLElement[] {
    const out: HTMLElement[] = [];
    if (headerChanged(this.#headerLines, runs)) out.push(this.#headRow);
    for (const i of changedRowIndexes(this.#startLines, this.#endLines, runs)) {
      const tr = this.#rows[i];
      if (tr !== undefined) out.push(tr);
    }

    return out;
  }

  #syncHeader(response: TableResponse, state: ViewOptions): void {
    const doc = this.element.ownerDocument;
    const columns = response.shownColumns;
    const row = this.#headRow;
    if (row.childElementCount !== columns + 1) {
      row.replaceChildren();
      const num = doc.createElement('th');
      num.className = 'folio-csv-rownum';
      num.scope = 'col';
      num.textContent = '#';
      num.title = 'Source line of the row';
      row.append(num);
      for (let c = 0; c < columns; c++) {
        const th = doc.createElement('th');
        th.scope = 'col';
        const button = doc.createElement('button');
        button.type = 'button';
        button.dataset['col'] = String(c);
        th.append(button);
        row.append(th);
      }
    }

    for (let c = 0; c < columns; c++) {
      const th = row.children[c + 1] as HTMLTableCellElement;
      const button = th.firstElementChild as HTMLButtonElement;
      const name = response.header?.[c] ?? '';
      const label = name.trim() === '' ? columnLabel(c) : name;
      if (button.textContent !== label) button.textContent = label;
      const dir = state.sort?.column === c ? state.sort.direction : undefined;
      th.setAttribute('aria-sort', dir === undefined ? 'none' : dir === 'asc' ? 'ascending' : 'descending');
      const numericClass = response.numeric[c] === true ? 'folio-csv-num' : '';
      if (th.className !== numericClass) th.className = numericClass;
      const title = `Sort by ${label}`;
      if (button.title !== title) button.title = title;
    }
  }

  #syncBody(response: TableResponse): void {
    const doc = this.element.ownerDocument;
    const columns = response.shownColumns;
    const rows = this.#rows;
    const body = this.#body;
    const count = response.rows.length;

    for (let i = 0; i < count; i++) {
      const cells = response.rows[i] ?? [];
      let tr = rows[i];
      let fresh = false;
      if (tr === undefined) {
        tr = doc.createElement('tr');
        rows.push(tr);
        fresh = true;
      } else if (tr.childElementCount !== columns + 1) {
        tr.replaceChildren();
        fresh = true;
      }

      if (fresh) {
        const num = doc.createElement('th');
        num.className = 'folio-csv-rownum';
        num.scope = 'row';
        tr.append(num);
        for (let c = 0; c < columns; c++) tr.append(doc.createElement('td'));
      }

      const start = String(response.startLines[i] ?? 1);
      const end = String(response.endLines[i] ?? 1);
      if (tr.dataset['sourceStart'] !== start) tr.dataset['sourceStart'] = start;
      if (tr.dataset['sourceEnd'] !== end) tr.dataset['sourceEnd'] = end;
      const rownum = tr.firstElementChild as HTMLElement;
      if (rownum.textContent !== start) rownum.textContent = start;
      for (let c = 0; c < columns; c++) {
        const td = tr.children[c + 1] as HTMLTableCellElement;
        const value = cells[c];
        const text = value ?? '';
        if (td.textContent !== text) td.textContent = text;
        const cls = (response.numeric[c] === true ? 'folio-csv-num' : '') + (value === undefined ? ' folio-csv-missing' : '');
        const className = cls.trim();
        if (td.className !== className) td.className = className;
      }

      if (tr.parentNode === null) body.append(tr);
    }

    for (let i = rows.length - 1; i >= count; i--) rows[i]?.remove();
    rows.length = count;
  }
}
