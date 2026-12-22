/**
 * Column sorting for the table view (folio-7aq.17, ADR 0251). A view operation only: it computes a row order
 * and never touches the document. DOM-free.
 *
 * - A column is numeric when every non-blank cell is a plain decimal number (optional sign, optional
 *   fraction, optional exponent; no thousands separators, currency or percent signs). Numeric columns sort
 *   by value.
 * - Any other column, including a column that mixes numbers and text, sorts as text with a locale-aware
 *   collator in natural order (`item2` before `item10`). Deciding per column keeps the order a total order,
 *   which a cell-by-cell "numbers first" rule would not.
 * - Blank cells sort last in both directions.
 * - The sort is stable: equal cells keep their source order, also when descending.
 */

export type SortDirection = 'asc' | 'desc';

export interface SortSpec {
  readonly column: number;
  readonly direction: SortDirection;
}

const NUMBER = /^[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?$/;

/** The numeric value of a cell, or `undefined` when it is not a plain number. */
export function parseNumber(cell: string): number | undefined {
  const s = cell.trim();
  if (!NUMBER.test(s)) return undefined;
  const value = Number(s);
  return Number.isFinite(value) ? value : undefined;
}

export function isBlank(cell: string): boolean {
  return cell.trim() === '';
}

/** True when the column has at least one value and every non-blank value is a number. */
export function isNumericColumn(values: readonly string[]): boolean {
  let any = false;
  for (const v of values) {
    if (isBlank(v)) continue;
    if (parseNumber(v) === undefined) return false;
    any = true;
  }

  return any;
}

/**
 * {@link isNumericColumn} for each of the first `columns` columns of `rows`, looking only at cells that exist: one very long
 * row does not cost every other row that many look-ups.
 */
export function numericColumns(rows: readonly (readonly string[])[], columns: number): boolean[] {
  const seen = new Array<boolean>(columns).fill(false);
  const text = new Array<boolean>(columns).fill(false);
  for (const row of rows) {
    const n = Math.min(row.length, columns);
    for (let c = 0; c < n; c++) {
      const cell = row[c] ?? '';
      if (text[c] === true || isBlank(cell)) continue;
      seen[c] = true;
      if (parseNumber(cell) === undefined) text[c] = true;
    }
  }

  return seen.map((s, c) => s && text[c] !== true);
}

export function createCollator(locale?: string): Intl.Collator {
  return new Intl.Collator(locale, { numeric: true });
}

/** Row indexes (into `rows`) in the order `spec` asks for. Rows shorter than the column count read as blank. */
export function sortedOrder(rows: readonly (readonly string[])[], spec: SortSpec, collator: Intl.Collator = createCollator()): number[] {
  const n = rows.length;
  const values: string[] = new Array<string>(n);
  for (let i = 0; i < n; i++) values[i] = rows[i]?.[spec.column] ?? '';
  const numeric = isNumericColumn(values);
  const keys: number[] = numeric ? values.map((v) => parseNumber(v) ?? 0) : [];
  const blank = values.map(isBlank);
  const order = Array.from({ length: n }, (_, i) => i);
  const sign = spec.direction === 'asc' ? 1 : -1;
  order.sort((i, j) => {
    if (blank[i] === true || blank[j] === true) {
      if (blank[i] === blank[j]) return i - j;
      return blank[i] === true ? 1 : -1;
    }

    const c = numeric ? (keys[i] ?? 0) - (keys[j] ?? 0) : collator.compare(values[i] ?? '', values[j] ?? '');
    return c === 0 ? i - j : c * sign;
  });
  return order;
}

/** Next state when a header is clicked: ascending, then descending, then unsorted; another column starts ascending. */
export function nextSort(current: SortSpec | null, column: number): SortSpec | null {
  if (current?.column !== column) return { column, direction: 'asc' };
  return current.direction === 'asc' ? { column, direction: 'desc' } : null;
}
