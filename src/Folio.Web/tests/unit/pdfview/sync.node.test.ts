/**
 * SyncTeX geometry of the PDF view (folio-7kw.5, ADR 0848): SyncTeX's top-down PDF points against pdf.js's user space, boxes as
 * fractions of the page, and where Jump to PDF scrolls.
 */
import { describe, expect, it } from 'vitest';
import { boxToUserSpace, revealScrollTop, toFractions, userSpaceToTopDown } from '../../../src/pdfview/sync';

const letter = [0, 0, 612, 792];

describe('boxToUserSpace', () => {
  it('turns a top-down box into its top-left and bottom-right user-space corners', () => {
    expect(boxToUserSpace({ x: 72, y: 100, w: 300, h: 12 }, letter)).toEqual([
      { x: 72, y: 692 },
      { x: 372, y: 680 },
    ]);
  });

  it('follows a view box that does not start at the origin', () => {
    expect(boxToUserSpace({ x: 10, y: 10, w: 1, h: 1 }, [20, 30, 632, 822])).toEqual([
      { x: 30, y: 812 },
      { x: 31, y: 811 },
    ]);
  });
});

describe('userSpaceToTopDown', () => {
  it('is the inverse for a point on the page and never negative', () => {
    expect(userSpaceToTopDown({ x: 72, y: 692 }, letter)).toEqual({ x: 72, y: 100 });
    expect(userSpaceToTopDown({ x: -5, y: 900 }, letter)).toEqual({ x: 0, y: 0 });
    expect(userSpaceToTopDown({ x: Number.NaN, y: 0 }, letter)).toEqual({ x: 0, y: 792 });
  });
});

describe('toFractions', () => {
  it('is the rectangle of two corners as fractions of the drawn page, in any corner order, clamped to it', () => {
    const near = (actual: { left: number; top: number; width: number; height: number }, expected: typeof actual): void => {
      expect(actual.left).toBeCloseTo(expected.left, 9);
      expect(actual.top).toBeCloseTo(expected.top, 9);
      expect(actual.width).toBeCloseTo(expected.width, 9);
      expect(actual.height).toBeCloseTo(expected.height, 9);
    };
    near(toFractions({ x: 72, y: 100 }, { x: 372, y: 112 }, 612, 792), { left: 72 / 612, top: 100 / 792, width: 300 / 612, height: 12 / 792 });
    expect(toFractions({ x: 372, y: 112 }, { x: 72, y: 100 }, 612, 792)).toEqual(toFractions({ x: 72, y: 100 }, { x: 372, y: 112 }, 612, 792));
    near(toFractions({ x: -50, y: 700 }, { x: 900, y: 900 }, 612, 792), { left: 0, top: 700 / 792, width: 1, height: 92 / 792 });
  });

  it('is empty for a page with no size', () => {
    expect(toFractions({ x: 1, y: 1 }, { x: 2, y: 2 }, 0, 792)).toEqual({ left: 0, top: 0, width: 0, height: 0 });
  });
});

describe('revealScrollTop', () => {
  it('puts the box a third of the way down the view, never above the top', () => {
    expect(revealScrollTop(800, 792, 0.5, 600)).toBe(800 + 396 - 200);
    expect(revealScrollTop(0, 792, 0.05, 600)).toBe(0);
    expect(revealScrollTop(0, 792, 2, 0)).toBe(792); // fraction clamped to the page
  });
});
