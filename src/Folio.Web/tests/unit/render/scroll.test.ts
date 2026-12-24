import { describe, expect, it } from 'vitest';
import { buildScrollMap, lineForY, yForLine } from '../../../src/render/scrollMap';
import { ScrollSync, type ScrollSurface } from '../../../src/render/scrollSync';

describe('scroll map', () => {
  // Front matter on lines 1-4, a heading on 6, a paragraph on 8-9, a raw HTML block on 11-13
  // (no attributes), a list on 15-17 with items, a code block on 19-30.
  const anchors = [
    { start: 6, end: 6, top: 0, bottom: 40 },
    { start: 8, end: 9, top: 56, bottom: 104 },
    { start: 15, end: 17, top: 300, bottom: 372 },
    { start: 15, end: 15, top: 300, bottom: 324 },
    { start: 16, end: 17, top: 324, bottom: 372 },
    { start: 19, end: 30, top: 388, bottom: 700 },
  ];
  const map = buildScrollMap(anchors, 31, 760);

  it('is monotone in both coordinates and spans the whole document', () => {
    const pts = map.points;
    expect(pts[0]).toEqual({ line: 1, y: 0 });
    expect(pts.at(-1)).toEqual({ line: 32, y: 760 });
    for (let i = 1; i < pts.length; i++) {
      expect(pts[i]?.line ?? 0).toBeGreaterThanOrEqual(pts[i - 1]?.line ?? 0);
      expect(pts[i]?.y ?? 0).toBeGreaterThanOrEqual(pts[i - 1]?.y ?? 0);
    }
  });

  it('maps block starts to element tops and interpolates inside blocks', () => {
    expect(yForLine(map, 8)).toBe(56);
    expect(yForLine(map, 9)).toBe(80);
    expect(yForLine(map, 19)).toBe(388);
    expect(yForLine(map, 25)).toBe(388 + (6 / 12) * 312);
    expect(lineForY(map, 80)).toBe(9);
  });

  it('maps front matter onto the top of the preview', () => {
    expect(yForLine(map, 1)).toBe(0);
    expect(yForLine(map, 4)).toBe(0);
    expect(lineForY(map, 0)).toBe(1); // preview at the top: editor at the top too
    expect(lineForY(map, 20)).toBe(6.5);
  });

  it('interpolates across a raw HTML block that has no source attributes', () => {
    // Lines 10-14 lie between the paragraph's bottom (line 10, 104) and the list's top (line 15, 300).
    expect(yForLine(map, 12)).toBeCloseTo(104 + (2 / 5) * 196, 6);
    expect(lineForY(map, 200)).toBeCloseTo(10 + (96 / 196) * 5, 6);
  });

  it('round-trips lines inside blocks', () => {
    for (const line of [6.5, 8, 8.75, 16.2, 20, 29.9]) expect(lineForY(map, yForLine(map, line))).toBeCloseTo(line, 6);
  });

  it('ignores hidden, inverted and out-of-range anchors', () => {
    const m = buildScrollMap(
      [
        { start: 3, end: 3, top: 50, bottom: 50 },
        { start: 5, end: 4, top: 10, bottom: 20 },
        { start: 7, end: 7, top: 100, bottom: 90 },
        { start: 2, end: 2, top: 10, bottom: 30 },
        { start: 4, end: 4, top: 5, bottom: 9 }, // runs backwards: dropped
      ],
      10,
      200,
    );
    expect(m.points).toEqual([
      { line: 1, y: 0 },
      { line: 2, y: 10 },
      { line: 3, y: 30 },
      { line: 11, y: 200 },
    ]);
  });

  it('copes with an empty preview', () => {
    const m = buildScrollMap([], 1, 0);
    expect(yForLine(m, 1)).toBe(0);
    expect(lineForY(m, 100)).toBe(2);
  });
});

/** A side with a linear line <-> pixel layout: `pxPerLine` per line, `viewport` visible. */
class FakeSurface implements ScrollSurface {
  top = 0;
  sets: number[] = [];
  constructor(
    readonly pxPerLine: number,
    readonly lines: number,
    readonly viewport: number,
  ) {}
  scrollTop(): number {
    return this.top;
  }
  maxScrollTop(): number {
    return Math.max(0, this.pxPerLine * this.lines - this.viewport);
  }
  setScrollTop(top: number): number {
    this.top = Math.min(this.maxScrollTop(), Math.max(0, top));
    this.sets.push(this.top);
    return this.top;
  }
  lineAt(top: number): number {
    return 1 + top / this.pxPerLine;
  }
  topForLine(line: number): number {
    return (line - 1) * this.pxPerLine;
  }
}

function setup(): { editor: FakeSurface; preview: FakeSurface; sync: ScrollSync; clock: { now: number }; run: () => void } {
  const editor = new FakeSurface(20, 1000, 500);
  const preview = new FakeSurface(30, 1000, 500);
  const clock = { now: 0 };
  const queue: (() => void)[] = [];
  const sync = new ScrollSync(editor, preview, { now: () => clock.now, schedule: (fn) => queue.push(fn) });
  sync.enabled = true;
  return {
    editor,
    preview,
    sync,
    clock,
    run: () => {
      while (queue.length > 0) queue.shift()?.();
    },
  };
}

describe('ScrollSync', () => {
  it('moves the preview to the editor top line', () => {
    const { editor, preview, sync, run } = setup();
    editor.top = 2000; // line 101
    sync.scrolled('editor');
    run();
    expect(preview.top).toBe(3000);
  });

  it('moves the editor to the preview top line', () => {
    const { editor, preview, sync, run } = setup();
    preview.top = 1500; // line 51
    sync.scrolled('preview');
    run();
    expect(editor.top).toBe(1000);
    expect(sync.lastSource).toBe('preview');
  });

  it('ignores the echo of its own scroll, so a sync never syncs back', () => {
    const { editor, preview, sync, run } = setup();
    editor.top = 2000;
    sync.scrolled('editor');
    run();
    expect(preview.sets).toEqual([3000]);
    sync.scrolled('preview'); // the event caused by the programmatic scroll
    run();
    expect(editor.sets).toEqual([]);
    expect(sync.lastSource).toBe('editor');
  });

  it('ignores a move that is reported while it is being made, as Monaco does', () => {
    const { editor, preview, sync, run } = setup();
    const set = editor.setScrollTop.bind(editor);
    editor.setScrollTop = (top) => {
      const reached = set(top);
      sync.scrolled('editor');
      return reached;
    };
    preview.top = 1500; // the user scrolled the preview to line 51
    sync.scrolled('preview');
    run();
    expect(editor.sets).toEqual([1000]);
    expect(preview.sets).toEqual([]); // the preview stays where the user put it
    expect(sync.lastSource).toBe('preview'); // and keeps its place when the document is drawn again

    // The user's next scroll of the editor counts.
    editor.top = 2000;
    sync.scrolled('editor');
    run();
    expect(preview.top).toBe(3000);
    expect(sync.lastSource).toBe('editor');
  });

  it('handles a user scroll of the other side during the echo window', () => {
    const { editor, preview, sync, run, clock } = setup();
    editor.top = 2000;
    sync.scrolled('editor');
    run();
    clock.now += 20;
    preview.top = 600; // the user scrolled the preview meanwhile
    sync.scrolled('preview');
    run();
    expect(editor.top).toBe(400);
  });

  it('forgets the expected echo after the window', () => {
    const { editor, sync, run, clock } = setup();
    editor.top = 2000;
    sync.scrolled('editor');
    run();
    clock.now += 1000;
    sync.scrolled('preview'); // same position, but long after: a real scroll event
    run();
    expect(editor.sets).toEqual([2000]); // already there: setScrollTop runs, nothing moves
  });

  it('coalesces a burst of scroll events into one sync', () => {
    const { editor, preview, sync, run } = setup();
    for (const top of [100, 200, 300]) {
      editor.top = top;
      sync.scrolled('editor');
    }

    run();
    expect(preview.sets).toEqual([450]);
  });

  it('pins the ends: top to top, bottom to bottom', () => {
    const { editor, preview, sync, run } = setup();
    editor.top = editor.maxScrollTop();
    sync.scrolled('editor');
    run();
    expect(preview.top).toBe(preview.maxScrollTop());
    editor.top = 0;
    sync.scrolled('editor');
    run();
    expect(preview.top).toBe(0);
  });

  it('does nothing while disabled but still records the side the user scrolled', () => {
    const { editor, preview, sync, run } = setup();
    sync.enabled = false;
    preview.top = 900;
    sync.scrolled('preview');
    run();
    expect(editor.sets).toEqual([]);
    expect(sync.lastSource).toBe('preview');
  });
});
