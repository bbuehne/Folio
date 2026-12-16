/**
 * The PDF view keeps the reader's place when a rebuilt PDF replaces the old one (folio-7kw.4, ADR 0203): read the position as a
 * page and fractions, put it back on the new layout, clamp it when the document got shorter, never jump to page 1.
 */
import { describe, expect, it } from 'vitest';
import { clampPosition, readPosition, samePosition, scrollTarget, TOP, type PageBox } from '../../../src/pdfview/position';

/** `count` pages of 1000 x 800 px with a 20 px gap, as pdf.js lays them out (top-aligned in a column). */
function column(count: number, height = 1000, width = 800, gap = 20): PageBox[] {
  return Array.from({ length: count }, (_, i) => ({ top: gap + i * (height + gap), height, left: 10, width }));
}

describe('readPosition', () => {
  it('names the page at the top edge and how far into it the view is', () => {
    const pages = column(6);
    expect(readPosition(0, 0, pages)).toEqual({ page: 1, top: 0, left: 0 });
    expect(readPosition(20 + 250, 0, pages)).toEqual({ page: 1, top: 0.25, left: 0 });
    expect(readPosition(20 + 2 * 1020 + 500, 0, pages)).toEqual({ page: 3, top: 0.5, left: 0 });
  });

  it('puts a view whose top is in the gap between pages at the top of the next page', () => {
    const pages = column(3);
    expect(readPosition(1020 + 5, 0, pages)).toEqual({ page: 2, top: 0, left: 0 });
  });

  it('reads the horizontal offset as a fraction of the page width when zoomed in', () => {
    const pages = column(2, 1000, 2000);
    expect(readPosition(20, 10 + 500, pages)).toEqual({ page: 1, top: 0, left: 0.25 });
  });

  it('is the top of the document when there are no pages', () => {
    expect(readPosition(500, 0, [])).toEqual(TOP);
  });

  it('stays on the last page past the end', () => {
    expect(readPosition(1e9, 0, column(2)).page).toBe(2);
  });
});

describe('clampPosition', () => {
  it('keeps a page that still exists, with its offset', () => {
    expect(clampPosition({ page: 4, top: 0.3, left: 0.1 }, 6)).toEqual({ page: 4, top: 0.3, left: 0.1 });
  });

  it('moves to the last page, same offset, when the rebuilt document is shorter', () => {
    expect(clampPosition({ page: 5, top: 0.6, left: 0 }, 2)).toEqual({ page: 2, top: 0.6, left: 0 });
  });

  it('never leaves the document', () => {
    expect(clampPosition({ page: 0, top: -1, left: 2 }, 3)).toEqual({ page: 1, top: 0, left: 1 });
    expect(clampPosition({ page: 3, top: 0.5, left: 0 }, 0)).toEqual(TOP);
  });
});

describe('scrollTarget', () => {
  it('is the inverse of readPosition on the same layout', () => {
    const pages = column(6);
    for (const scrollTop of [0, 270, 1020, 2560, 5000]) {
      const position = readPosition(scrollTop, 0, pages);
      expect(scrollTarget(position, pages)?.top).toBeCloseTo(Math.max(scrollTop, (pages[position.page - 1]?.top ?? 0)), 6);
    }
  });

  it('puts the reader at the same place in the page on a layout of another zoom (the rebuilt PDF at 150%)', () => {
    const before = readPosition(20 + 3 * 1020 + 400, 0, column(6));
    const after = column(6, 1500, 1200, 20);
    expect(scrollTarget(before, after)).toEqual({ top: 20 + 3 * 1520 + 600, left: 10 });
  });

  it('clamps to the last page of a shorter document instead of the first page', () => {
    const before = readPosition(20 + 4 * 1020 + 100, 0, column(6));
    expect(before.page).toBe(5);
    const target = scrollTarget(before, column(2));
    expect(target?.top).toBe(1040 + 100);
  });

  it('is null before the pages are laid out', () => {
    expect(scrollTarget({ page: 1, top: 0, left: 0 }, [])).toBeNull();
  });
});

describe('samePosition', () => {
  it('ignores rounding noise', () => {
    expect(samePosition({ page: 2, top: 0.5, left: 0 }, { page: 2, top: 0.50000001, left: 0 })).toBe(true);
    expect(samePosition({ page: 2, top: 0.5, left: 0 }, { page: 3, top: 0.5, left: 0 })).toBe(false);
  });
});
