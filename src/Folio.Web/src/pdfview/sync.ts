/**
 * The geometry of SyncTeX in the PDF view (folio-7kw.5, ADR 0848). SyncTeX measures in PDF points from a page's top-left corner
 * with y going down; pdf.js's page viewport converts PDF user space (origin bottom-left of the view box, y up). These helpers are
 * the bridge between the two, pure and DOM-free so the node tests cover them; the viewer does the pdf.js calls.
 */
import type { PdfBox } from './protocol';

/** A point. */
export interface Point {
  readonly x: number;
  readonly y: number;
}

/** A rectangle as fractions (0 to 1) of a page's width and height, from its top-left corner. */
export interface FractionRect {
  readonly left: number;
  readonly top: number;
  readonly width: number;
  readonly height: number;
}

function finite(value: number): number {
  return Number.isFinite(value) ? value : 0;
}

function clamp01(value: number): number {
  return Math.min(1, Math.max(0, finite(value)));
}

/**
 * The top-left and bottom-right corners of `box` (SyncTeX convention) in PDF user space, for a page whose view box is
 * `[xMin, yMin, xMax, yMax]`.
 */
export function boxToUserSpace(box: PdfBox, viewBox: readonly number[]): [Point, Point] {
  const xMin = finite(viewBox[0] ?? 0);
  const yMax = finite(viewBox[3] ?? 0);
  return [
    { x: xMin + box.x, y: yMax - box.y },
    { x: xMin + box.x + box.w, y: yMax - (box.y + box.h) },
  ];
}

/** A point in PDF user space as SyncTeX sees it: points from the view box's top-left corner, y going down, never negative. */
export function userSpaceToTopDown(point: Point, viewBox: readonly number[]): Point {
  const xMin = finite(viewBox[0] ?? 0);
  const yMax = finite(viewBox[3] ?? 0);
  return { x: Math.max(0, finite(point.x - xMin)), y: Math.max(0, finite(yMax - point.y)) };
}

/**
 * The rectangle spanned by two viewport points (CSS pixels of a page drawn `width` × `height`), as fractions of the page, clamped
 * to it. Fractions keep a highlight in place when the page is zoomed while it shows.
 */
export function toFractions(a: Point, b: Point, width: number, height: number): FractionRect {
  if (!(width > 0) || !(height > 0)) return { left: 0, top: 0, width: 0, height: 0 };
  const left = clamp01(Math.min(a.x, b.x) / width);
  const top = clamp01(Math.min(a.y, b.y) / height);
  const right = clamp01(Math.max(a.x, b.x) / width);
  const bottom = clamp01(Math.max(a.y, b.y) / height);
  return { left, top, width: right - left, height: bottom - top };
}

/**
 * Where to scroll the container so a box at `fractionTop` of a page (top `pageTop`, height `pageHeight`, CSS pixels in the
 * container) is a third of the way down a view `viewHeight` tall: the place a reader's eye goes first.
 */
export function revealScrollTop(pageTop: number, pageHeight: number, fractionTop: number, viewHeight: number): number {
  return Math.max(0, finite(pageTop + clamp01(fractionTop) * Math.max(0, pageHeight) - Math.max(0, viewHeight) / 3));
}
