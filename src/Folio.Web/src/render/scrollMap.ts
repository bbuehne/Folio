/**
 * Source line <-> preview position mapping for scroll sync (folio-7aq.14, ADR 0217). Pure math, no DOM.
 *
 * Lines are continuous: line 12.5 is halfway down source line 12. Every preview element with
 * `data-source-start` / `data-source-end` (ADR 0212) contributes two points: (start, top) and
 * (end + 1, bottom). With (1, 0) and (lineCount + 1, contentHeight) at the ends, the points are sorted
 * and made monotone in both coordinates, and positions between points are interpolated linearly.
 * Source ranges without elements (blank lines, front matter, raw HTML blocks, which carry no
 * attributes) therefore map onto the space between their neighbours.
 */

/** One preview element with source positions: lines (1-based, inclusive) and its vertical extent. */
export interface Anchor {
  readonly start: number;
  readonly end: number;
  readonly top: number;
  readonly bottom: number;
}

export interface MapPoint {
  readonly line: number;
  readonly y: number;
}

export interface ScrollMap {
  /** Sorted by line, then y; non-decreasing in both. */
  readonly points: readonly MapPoint[];
}

export function buildScrollMap(anchors: readonly Anchor[], lineCount: number, contentHeight: number): ScrollMap {
  const lastLine = Math.max(1, lineCount) + 1;
  const height = Math.max(0, contentHeight);
  const raw: MapPoint[] = [];
  for (const a of anchors) {
    if (!Number.isFinite(a.start) || !Number.isFinite(a.end) || a.end < a.start || a.bottom < a.top) continue;
    if (a.bottom - a.top <= 0) continue; // hidden or empty: no extent to map onto
    raw.push({ line: a.start, y: a.top }, { line: a.end + 1, y: a.bottom });
  }

  raw.sort((p, q) => p.line - q.line || p.y - q.y);
  const points: MapPoint[] = [{ line: 1, y: 0 }];
  for (const p of raw) {
    const last = points[points.length - 1];
    if (last === undefined || p.line < 1 || p.line > lastLine || p.y > height) continue;
    if (p.y < last.y) continue; // would run backwards: drop it, keep the map monotone
    if (p.line === last.line && p.y === last.y) continue;
    points.push(p);
  }

  const last = points[points.length - 1];
  if (last !== undefined && (last.line < lastLine || last.y < height)) points.push({ line: Math.max(lastLine, last.line), y: Math.max(height, last.y) });
  return { points };
}

function interpolate(x: number, x0: number, x1: number, y0: number, y1: number): number {
  if (x1 <= x0) return y1;
  return y0 + ((x - x0) / (x1 - x0)) * (y1 - y0);
}

/** Preview position for a (fractional) source line. At a line with several points, the last (lowest) wins. */
export function yForLine(map: ScrollMap, line: number): number {
  const pts = map.points;
  const first = pts[0];
  const end = pts[pts.length - 1];
  if (first === undefined || end === undefined) return 0;
  if (line <= first.line) return first.y;
  if (line >= end.line) return end.y;
  // Last point with point.line <= line.
  let lo = 0;
  let hi = pts.length - 1;
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1;
    if ((pts[mid]?.line ?? Infinity) <= line) lo = mid;
    else hi = mid - 1;
  }

  const a = pts[lo];
  const b = pts[lo + 1];
  if (a === undefined) return 0;
  if (b === undefined) return a.y;
  return interpolate(line, a.line, b.line, a.y, b.y);
}

/** Source line (fractional) at a preview position. Inside a gap between blocks the line stays constant. */
export function lineForY(map: ScrollMap, y: number): number {
  const pts = map.points;
  const first = pts[0];
  const end = pts[pts.length - 1];
  if (first === undefined || end === undefined) return 1;
  if (y <= first.y) return first.line;
  if (y >= end.y) return end.line;
  let lo = 0;
  let hi = pts.length - 1;
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1;
    if ((pts[mid]?.y ?? Infinity) <= y) lo = mid;
    else hi = mid - 1;
  }

  const a = pts[lo];
  const b = pts[lo + 1];
  if (a === undefined) return 1;
  if (b === undefined) return a.line;
  return interpolate(y, a.y, b.y, a.line, b.line);
}
