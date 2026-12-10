/**
 * The table model of the CSV/TSV view (folio-7aq.17, ADR 0250 to 0253): request/response types shared by the
 * page and the table worker, and `TableBuilder`, which parses, sorts and caps. DOM-free.
 *
 * Stateless from the page's point of view: every request carries the whole text and the view options
 * (header row, sort, row limit); the builder only caches the last parse, keyed by the text, so a click on a
 * header (same text, new sort) does not parse again.
 */
import { type DelimitedFormat, type ParsedTable, parseDelimited } from './parse';
import { createCollator, isNumericColumn, sortedOrder, type SortSpec } from './sort';

/** Rows shown at first and added by each "Show more" (ADR 0252). */
export const DEFAULT_ROW_LIMIT = 2000;
export const ROW_LIMIT_STEP = 2000;

export interface TableRequest {
  readonly id: number;
  readonly text: string;
  readonly format: DelimitedFormat;
  /** The first record is the header (default true, ADR 0251). */
  readonly headerRow: boolean;
  readonly sort: SortSpec | null;
  /** At most this many data rows are returned. */
  readonly limit: number;
  readonly locale?: string;
}

export interface TableResponse {
  readonly id: number;
  /** Set when the table could not be built; the other fields are then empty. */
  readonly error?: string;
  readonly delimiter: string;
  /** Header cells (the first record), or null when the first row is data. */
  readonly header: string[] | null;
  /** Source lines of the header record, when there is one. */
  readonly headerLines: readonly [number, number] | null;
  /** Rows to show, in display order, each as is (not padded). */
  readonly rows: string[][];
  readonly startLines: number[];
  readonly endLines: number[];
  /** Data rows in the document (not only the ones returned). */
  readonly totalRows: number;
  /** Widest record, header included. */
  readonly columns: number;
  /** True when records have different numbers of fields. */
  readonly ragged: boolean;
  /** Per column: every non-blank cell is a number (right-aligned). */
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
    ragged: false,
    numeric: [],
    truncated: false,
    lineCount: 1,
    parseMs: 0,
    sortMs: 0,
  };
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

    const numeric: boolean[] = [];
    for (let c = 0; c < columns; c++) {
      const values: string[] = new Array<string>(data.length);
      for (let i = 0; i < data.length; i++) values[i] = data[i]?.[c] ?? '';
      numeric.push(isNumericColumn(values));
    }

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

    const limit = Math.max(0, Math.floor(request.limit));
    const count = Math.min(limit, data.length);
    const rows: string[][] = new Array<string[]>(count);
    const startLines: number[] = new Array<number>(count);
    const endLines: number[] = new Array<number>(count);
    for (let i = 0; i < count; i++) {
      const src = order === undefined ? i : (order[i] ?? i);
      rows[i] = data[src] ?? [];
      startLines[i] = dataStarts[src] ?? 1;
      endLines[i] = dataEnds[src] ?? 1;
    }

    return {
      id: request.id,
      delimiter: parsed.delimiter,
      header: headerLines === null ? null : (all[0] ?? []),
      headerLines,
      rows,
      startLines,
      endLines,
      totalRows,
      columns,
      ragged,
      numeric,
      truncated: count < data.length,
      lineCount: parsed.lineCount,
      parseMs: Math.round(parseMs * 10) / 10,
      sortMs: Math.round(sortMs * 10) / 10,
    };
  }
}
