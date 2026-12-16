/**
 * The reading position of the PDF view (folio-7kw.4, ADR 0203): read from the scrolled container, and put back after a rebuild,
 * so an agent's edit that recompiles the PDF leaves the reader on the same page at the same place (clamped when the document got
 * shorter), never back at page 1. Pure and DOM-free: the viewer passes the page boxes it measured.
 */
import type { PdfPosition } from './protocol';

/** A page's box inside the scrolled container, in CSS pixels from the container's content origin. */
export interface PageBox {
  readonly top: number;
  readonly height: number;
  readonly left: number;
  readonly width: number;
}

/** The top of the document. */
export const TOP: PdfPosition = { page: 1, top: 0, left: 0 };

function clamp01(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.min(1, Math.max(0, value));
}

/**
 * The position for a container scrolled to `scrollTop`/`scrollLeft` over `pages` (in document order). The page is the one whose
 * box holds the top edge of the view; between two pages (in the gap) it is the next page at offset 0.
 */
export function readPosition(scrollTop: number, scrollLeft: number, pages: readonly PageBox[]): PdfPosition {
  if (pages.length === 0) return TOP;
  const y = Math.max(0, Number.isFinite(scrollTop) ? scrollTop : 0);
  let index = pages.length - 1;
  for (let i = 0; i < pages.length; i++) {
    const page = pages[i];
    if (page === undefined) continue;
    if (y < page.top + page.height) {
      index = i;
      break;
    }
  }

  const page = pages[index];
  if (page === undefined || page.height <= 0) return { page: index + 1, top: 0, left: 0 };
  const top = clamp01((y - page.top) / page.height);
  const left = page.width > 0 ? clamp01((Math.max(0, scrollLeft) - page.left) / page.width) : 0;
  return { page: index + 1, top, left };
}

/**
 * `position` for a document of `pageCount` pages: unchanged when the page still exists; when the document got shorter, the last
 * page at the same offset into it (the nearest place to where the reader was). Never page 1 just because a rebuild happened.
 */
export function clampPosition(position: PdfPosition, pageCount: number): PdfPosition {
  if (pageCount < 1) return TOP;
  const page = Math.min(Math.max(1, Math.trunc(position.page)), pageCount);
  return { page, top: clamp01(position.top), left: clamp01(position.left) };
}

/** Where to scroll the container to show `position` over `pages`; null when the page has no box yet. */
export function scrollTarget(position: PdfPosition, pages: readonly PageBox[]): { top: number; left: number } | null {
  const clamped = clampPosition(position, pages.length);
  const page = pages[clamped.page - 1];
  if (page === undefined) return null;
  return {
    top: Math.max(0, page.top + clamped.top * page.height),
    left: Math.max(0, page.left + clamped.left * page.width),
  };
}

/** True when two positions are the same to within rounding (a scroll event that did not move the reader is not reported). */
export function samePosition(a: PdfPosition, b: PdfPosition): boolean {
  return a.page === b.page && Math.abs(a.top - b.top) < 1e-4 && Math.abs(a.left - b.left) < 1e-4;
}
