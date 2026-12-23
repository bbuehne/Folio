/**
 * Where the rows of the log view stand (folio-d64.8, ADR 0874): every row has the same height but the opened ones, whose measured heights are
 * kept. DOM-free. Heights and positions are in the list's own pixels (before the content zoom).
 */

/** Most rows in one list. A filter reaches the lines before them; Raw shows them all. */
export const MAX_ROWS = 500_000;
/** Chromium keeps positions in 1/64 physical pixels in 32 bits, so nothing can be higher than about 33.5 million of them. */
const MAX_PHYSICAL_HEIGHT = 30_000_000;

/** How many rows fit in one list at this row height, zoom and screen scale. */
export function rowLimit(rowHeight: number, zoom: number, pixelRatio: number): number {
  return Math.max(1, Math.min(MAX_ROWS, Math.floor(MAX_PHYSICAL_HEIGHT / (rowHeight * zoom * pixelRatio))));
}

export class RowLayout {
  readonly rowHeight: number;
  readonly count: number;
  /** The rows with a height of their own, in order, with how much more than a usual row the ones up to each take. */
  readonly #rows: readonly number[];
  readonly #extra: readonly number[];

  /** `heights`: row number and height of the opened rows, in order. */
  constructor(rowHeight: number, count: number, heights: readonly (readonly [number, number])[] = []) {
    this.rowHeight = rowHeight;
    this.count = count;
    this.#rows = heights.map(([row]) => row);
    let sum = 0;
    this.#extra = heights.map(([, height]) => (sum += height - rowHeight));
  }

  get height(): number {
    return this.topOf(this.count);
  }

  topOf(row: number): number {
    let lo = 0;
    let hi = this.#rows.length;
    while (lo < hi) {
      const mid = (lo + hi) >>> 1;
      if ((this.#rows[mid] ?? 0) < row) lo = mid + 1;
      else hi = mid;
    }

    return row * this.rowHeight + (this.#extra[lo - 1] ?? 0);
  }

  /** The row at height `y`; the first or last one outside the list. */
  rowAt(y: number): number {
    let lo = 0;
    let hi = Math.max(0, this.count - 1);
    while (lo < hi) {
      const mid = (lo + hi + 1) >>> 1;
      if (this.topOf(mid) <= y) lo = mid;
      else hi = mid - 1;
    }

    return lo;
  }
}
