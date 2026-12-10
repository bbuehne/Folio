/**
 * Which table rows a reload changed (folio-2ep, ADR 0370). Pure: no DOM. A row is identified by the source lines its record
 * occupies (`startLines`/`endLines` of the table response), never by its index, so a view-only sort cannot mark the wrong row.
 */
import { intersectsLines, type LineRange } from '../editor/changedRegions';

/** Indexes (into the arrays, i.e. display order) of the rows whose source lines share a line with a changed run. */
export function changedRowIndexes(startLines: readonly number[], endLines: readonly number[], runs: readonly LineRange[]): number[] {
  const out: number[] = [];
  if (runs.length === 0) return out;
  for (let i = 0; i < startLines.length; i++) {
    const start = startLines[i];
    if (start === undefined) continue;
    if (intersectsLines(runs, start, endLines[i] ?? start)) out.push(i);
  }

  return out;
}

/** True when the header record (`headerLines`, or null when the first row is data) shares a line with a changed run. */
export function headerChanged(headerLines: readonly [number, number] | null, runs: readonly LineRange[]): boolean {
  return headerLines !== null && intersectsLines(runs, headerLines[0], headerLines[1]);
}
