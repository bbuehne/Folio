/**
 * The table model of the CSV/TSV view (folio-7aq.17, ADR 0250 to 0253): request/response types shared by the
 * page and the table worker, and `TableBuilder`, which parses, sorts and caps. DOM-free.
 *
 * Stateless from the page's point of view: every request carries the whole text and the view options
 * (header row, sort, limits); the builder only caches the last parse, keyed by the text, so a click on a
 * header (same text, new sort) does not parse again.
 */
import { type DelimitedFormat, type ParsedTable, parseDelimited } from './parse';
import { createCollator, numericColumns, sortedOrder, type SortSpec } from './sort';

/** Rows shown at first and added by each "Show more" (ADR 0252). */
export const DEFAULT_ROW_LIMIT = 2000;
export const ROW_LIMIT_STEP = 2000;
/** Columns shown at first and added by each "Show more columns" (ADR 0863). */
export const DEFAULT_COLUMN_LIMIT = 1000;
export const COLUMN_LIMIT_STEP = 1000;
/**
 * Cells (rows times columns, empty ones too: each is an element) shown at first and added by each "Show more" (ADR 0863):
 * 2,000 rows of 100 columns. A wider table starts with fewer rows.
 */
export const DEFAULT_CELL_LIMIT = 200_000;
export const CELL_LIMIT_STEP = 200_000;

/** How much of a table is shown: at most `rows` rows, `columns` columns and `cells` cells, but always at least one row. */
export interface TableLimits {
  readonly rows: number;
  readonly columns: number;
  readonly cells: number;
}

export const DEFAULT_TABLE_LIMITS: TableLimits = { rows: DEFAULT_ROW_LIMIT, columns: DEFAULT_COLUMN_LIMIT, cells: DEFAULT_CELL_LIMIT };

/** The size of the part of a table of `totalRows` by `totalColumns` that `limits` let through. */
export function shownSize(limits: TableLimits, totalRows: number, totalColumns: number): { readonly rows: number; readonly columns: number } {
  const columns = Math.min(totalColumns, Math.max(1, Math.floor(limits.columns)));
  const byCells = columns === 0 ? Number.POSITIVE_INFINITY : Math.max(1, Math.floor(limits.cells / columns));
  return { rows: Math.min(totalRows, Math.max(0, Math.floor(limits.rows)), byCells), columns };
}

export interface TableRequest {
  readonly id: number;
  readonly text: string;
  readonly format: DelimitedFormat;
  /** The first record is the header (default true, ADR 0251). */
  readonly headerRow: boolean;
  readonly sort: SortSpec | null;
  /** Only this much of the table is returned. */
  readonly limits: TableLimits;
  readonly locale?: string;
}

export interface TableResponse {
  readonly id: number;
  /** Set when the table could not be built; the other fields are then empty. */
  readonly error?: string;
  readonly delimiter: string;
  /** Header cells (the first record) of the shown columns, or null when the first row is data. */
  readonly header: string[] | null;
  /** Source lines of the header record, when there is one. */
  readonly headerLines: readonly [number, number] | null;
  /** Rows to show, in display order, cut to the shown columns (not padded). */
  readonly rows: string[][];
  readonly startLines: number[];
  readonly endLines: number[];
  /** Data rows in the document (not only the ones returned). */
  readonly totalRows: number;
  /** Widest record of the document, header included (not only the columns returned). */
  readonly columns: number;
  /** The first so many columns are returned. */
  readonly shownColumns: number;
  /** True when records have different numbers of fields. */
  readonly ragged: boolean;
  /** Per shown column: every non-blank cell is a number (right-aligned). */
  readonly numeric: boolean[];
  readonly truncated: boolean;
  readonly lineCount: number;
  readonly parseMs: number;
  readonly sortMs: number;
}

export interface TableBackend {
  render(request: TableRequest): Promise<TableResponse>;
  dispose(): void;
}

export function emptyResponse(id: number, error?: string): TableResponse {
  return {
    id,
    ...(error === undefined ? {} : { error }),
    delimiter: ',',
    header: null,
    headerLines: null,
    rows: [],
    startLines: [],
    endLines: [],
    totalRows: 0,
    columns: 0,
    shownColumns: 0,
    ragged: false,
    numeric: [],
    truncated: false,
    lineCount: 1,
    parseMs: 0,
    sortMs: 0,
  };
}

/** The first `columns` cells of `row`; the row itself when it has no more. */
function cut(row: string[], columns: number): string[] {
  return row.length > columns ? row.slice(0, columns) : row;
}

export class TableBuilder {
  #lastText: string | undefined;
  #lastFormat: DelimitedFormat | undefined;
  #last: ParsedTable | undefined;
  readonly #now: () => number;
  #collator: Intl.Collator | undefined;
  #collatorLocale: string | undefined;

  constructor(now: () => number = () => performance.now()) {
    this.#now = now;
  }

  build(request: TableRequest): TableResponse {
    let parsed = this.#last;
    let parseMs = 0; // 0 when served from the cache
    if (parsed === undefined || this.#lastText !== request.text || this.#lastFormat !== request.format) {
      const t0 = this.#now();
      parsed = parseDelimited(request.text, request.format);
      parseMs = this.#now() - t0;
      this.#last = parsed;
      this.#lastText = request.text;
      this.#lastFormat = request.format;
    }

    const all = parsed.rows;
    const headerLines = request.headerRow && all.length > 0 ? ([parsed.startLines[0] ?? 1, parsed.endLines[0] ?? 1] as const) : null;
    const offset = headerLines === null ? 0 : 1;
    const totalRows = all.length - offset;
    let columns = 0;
    let ragged = false;
    for (const row of all) {
      if (columns !== 0 && row.length !== columns) ragged = true;
      if (row.length > columns) columns = row.length;
    }

    const data = offset === 0 ? all : all.slice(1);
    const dataStarts = offset === 0 ? parsed.startLines : parsed.startLines.slice(1);
    const dataEnds = offset === 0 ? parsed.endLines : parsed.endLines.slice(1);

    const { rows: count, columns: shownColumns } = shownSize(request.limits, data.length, columns);
    const numeric = numericColumns(data, shownColumns);

    const t1 = this.#now();
    let order: number[] | undefined;
    if (request.sort !== null && request.sort.column >= 0 && request.sort.column < columns) {
      if (this.#collator === undefined || this.#collatorLocale !== request.locale) {
        this.#collator = createCollator(request.locale);
        this.#collatorLocale = request.locale;
      }

      order = sortedOrder(data, request.sort, this.#collator);
    }

    const sortMs = order === undefined ? 0 : this.#now() - t1;

    const rows: string[][] = new Array<string[]>(count);
    const startLines: number[] = new Array<number>(count);
    const endLines: number[] = new Array<number>(count);
    for (let i = 0; i < count; i++) {
      const src = order === undefined ? i : (order[i] ?? i);
      rows[i] = cut(data[src] ?? [], shownColumns);
      startLines[i] = dataStarts[src] ?? 1;
      endLines[i] = dataEnds[src] ?? 1;
    }

    return {
      id: request.id,
      delimiter: parsed.delimiter,
      header: headerLines === null ? null : cut(all[0] ?? [], shownColumns),
      headerLines,
      rows,
      startLines,
      endLines,
      totalRows,
      columns,
      shownColumns,
      ragged,
      numeric,
      truncated: count < data.length,
      lineCount: parsed.lineCount,
      parseMs: Math.round(parseMs * 10) / 10,
      sortMs: Math.round(sortMs * 10) / 10,
    };
  }
}
