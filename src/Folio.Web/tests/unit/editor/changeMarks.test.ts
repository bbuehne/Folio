// Lasting change marks: the pure parts and the tracker (folio-d64.2.1, ADR 0834).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { TextEdit } from '../../../src/bridge/protocol';
import type { LineRange } from '../../../src/editor/changedRegions';
import { ChangeMarkTracker, mapRunsThroughEdits, type MarksState, mergeRuns, separatorSlots, stepMark, stepRun } from '../../../src/editor/changeMarks';

const edit = (startLine: number, startColumn: number, endLine: number, endColumn: number, text: string): TextEdit => ({ range: { startLine, startColumn, endLine, endColumn }, text });
const run = (start: number, end = start): LineRange => ({ start, end });

describe('mapRunsThroughEdits (marks across later reloads)', () => {
  it('keeps runs above an edit and moves runs below it by the lines the edit added or removed', () => {
    const runs = [run(2), run(8, 9)];
    expect(mapRunsThroughEdits(runs, [edit(4, 1, 4, 5, 'a\nb\nc')])).toEqual([run(2), run(10, 11)]);
    expect(mapRunsThroughEdits(runs, [edit(4, 1, 6, 1, '')])).toEqual([run(2), run(6, 7)]); // two lines deleted above
  });

  it('drops a run whose lines were all deleted, and keeps one that is only partly deleted', () => {
    expect(mapRunsThroughEdits([run(3, 4)], [edit(3, 1, 5, 1, '')])).toEqual([]);
    expect(mapRunsThroughEdits([run(3, 5)], [edit(4, 1, 5, 1, '')])).toEqual([run(3, 4)]);
    expect(mapRunsThroughEdits([run(3, 5)], [edit(2, 1, 4, 1, '')])).toEqual([run(2, 3)]);
  });

  it('grows a run over text that replaced part of it, and does not grow it over text inserted at its edges', () => {
    expect(mapRunsThroughEdits([run(3, 4)], [edit(3, 2, 3, 4, 'x\ny')])).toEqual([run(3, 5)]); // inside the first line
    expect(mapRunsThroughEdits([run(3, 4)], [edit(5, 1, 5, 1, 'new\n')])).toEqual([run(3, 4)]); // below the run
    expect(mapRunsThroughEdits([run(3, 4)], [edit(3, 1, 3, 1, 'new\n')])).toEqual([run(4, 5)]); // above its first line
  });

  it('maps through several edits in any order, and a run the same lines when an edit only changes text on a line', () => {
    const edits = [edit(1, 1, 1, 1, 'top\n'), edit(6, 1, 7, 1, '')];
    expect(mapRunsThroughEdits([run(3), run(9)], edits)).toEqual([run(4), run(9)]);
    expect(mapRunsThroughEdits([run(3), run(9)], [...edits].reverse())).toEqual([run(4), run(9)]);
    expect(mapRunsThroughEdits([run(3)], [edit(3, 2, 3, 3, 'Z')])).toEqual([run(3)]);
  });

  it('drops the runs the user touched when asked to (typing), and moves the others', () => {
    const runs = [run(2), run(5, 6), run(9)];
    expect(mapRunsThroughEdits(runs, [edit(5, 3, 5, 3, 'x')], true)).toEqual([run(2), run(9)]);
    expect(mapRunsThroughEdits(runs, [edit(1, 1, 1, 1, '\n')], true)).toEqual([run(3), run(6, 7), run(10)]);
    // Enter at the end of a marked line splits it: touched.
    expect(mapRunsThroughEdits(runs, [edit(2, 4, 2, 4, '\n')], true)).toEqual([run(6, 7), run(10)]);
    // Deleting the line right below a run does not touch the run.
    expect(mapRunsThroughEdits(runs, [edit(3, 1, 4, 1, '')], true)).toEqual([run(2), run(4, 5), run(8)]);
  });

  it('returns the runs unchanged for no edits', () => {
    expect(mapRunsThroughEdits([run(2)], [])).toEqual([run(2)]);
  });
});

describe('mergeRuns', () => {
  it('sorts, merges overlapping and adjacent runs', () => {
    expect(mergeRuns([run(8, 9), run(2, 3), run(4), run(3, 6)])).toEqual([run(2, 6), run(8, 9)]);
  });
});

describe('stepRun (F8 in the raw view)', () => {
  const runs = [run(3), run(10, 12), run(20)];
  it('goes to the first run below the caret and wraps', () => {
    expect(stepRun(runs, 1, 1)).toEqual(run(3));
    expect(stepRun(runs, 3, 1)).toEqual(run(10, 12));
    expect(stepRun(runs, 11, 1)).toEqual(run(20));
    expect(stepRun(runs, 20, 1)).toEqual(run(3));
  });

  it('goes to the last run above the caret and wraps', () => {
    expect(stepRun(runs, 25, -1)).toEqual(run(20));
    expect(stepRun(runs, 20, -1)).toEqual(run(10, 12));
    expect(stepRun(runs, 11, -1)).toEqual(run(3));
    expect(stepRun(runs, 3, -1)).toEqual(run(20));
  });

  it('has nowhere to go without runs', () => {
    expect(stepRun([], 1, 1)).toBeUndefined();
  });
});

describe('stepMark (F8 in the rendered view)', () => {
  it('continues from the mark it went to last, wrapping', () => {
    expect(stepMark([10, 200, 400], 0, 1)).toBe(1);
    expect(stepMark([10, 200, 400], 2, 1)).toBe(0);
    expect(stepMark([10, 200, 400], 0, -1)).toBe(2);
  });

  it('starts from the top edge of the view when it has no last mark', () => {
    expect(stepMark([-300, -20, 150, 600], undefined, 1)).toBe(2);
    expect(stepMark([-300, -20, 150, 600], undefined, -1)).toBe(1);
    expect(stepMark([-300, -20], undefined, 1)).toBe(0); // nothing below: wraps to the first
    expect(stepMark([10, 20], undefined, -1)).toBe(1); // nothing above: wraps to the last
    expect(stepMark([], undefined, 1)).toBeUndefined();
  });
});

describe('separatorSlots (the deletion separator)', () => {
  // Blocks: heading 1, paragraphs on lines 3, 5-6 and 9.
  const blocks = [
    { start: 1, end: 1 },
    { start: 3, end: 3 },
    { start: 5, end: 6 },
    { start: 9, end: 9 },
  ];

  it('puts a separator in front of the block after a run that falls in the gap between two blocks', () => {
    expect(separatorSlots([run(4)], blocks)).toEqual([2]);
    expect(separatorSlots([run(7, 8)], blocks)).toEqual([3]);
    expect(separatorSlots([run(2), run(7)], blocks)).toEqual([1, 3]);
  });

  it('puts none for a run that shares a line with a block (that block is marked), before the first or after the last block', () => {
    expect(separatorSlots([run(3)], blocks)).toEqual([]);
    expect(separatorSlots([run(4, 5)], blocks)).toEqual([]);
    expect(separatorSlots([run(6, 7)], blocks)).toEqual([]);
    expect(separatorSlots([run(10)], blocks)).toEqual([]);
    expect(separatorSlots([run(1)], blocks)).toEqual([]);
    expect(separatorSlots([run(4)], [{ start: 5, end: 5 }])).toEqual([]); // before the only block
  });

  it('puts one separator for two runs in the same gap', () => {
    expect(separatorSlots([run(7), run(8)], blocks)).toEqual([3]);
  });
});

describe('ChangeMarkTracker', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  function setup(mode?: MarksState['mode']): { tracker: ChangeMarkTracker; states: MarksState[]; writes: number[] } {
    const states: MarksState[] = [];
    const writes: number[] = [];
    const tracker = new ChangeMarkTracker({
      onChange: (s) => states.push(s),
      onWrite: (n) => writes.push(n),
    });
    if (mode !== undefined) tracker.setMode(mode);
    states.length = 0;
    return { tracker, states, writes };
  }

  it('untilNextWrite: a write marks its lines, plays the fade (fresh) for 1.8 s, then keeps them steady until the next write replaces them', () => {
    const { tracker, states, writes } = setup();
    tracker.hostWrite([run(3), run(7)], [edit(3, 1, 3, 2, 'x'), edit(7, 1, 7, 2, 'y')]);
    expect(writes).toEqual([2]);
    expect(tracker.state.runs).toEqual([run(3), run(7)]);
    expect(tracker.state.fresh).toEqual([run(3), run(7)]);
    expect(tracker.count).toBe(2);
    vi.advanceTimersByTime(1799);
    expect(tracker.state.fresh).toHaveLength(2);
    vi.advanceTimersByTime(2);
    expect(tracker.state.fresh).toEqual([]);
    expect(tracker.state.runs).toEqual([run(3), run(7)]); // steady
    expect(states.at(-1)?.fresh).toEqual([]);
    tracker.hostWrite([run(5)], [edit(5, 1, 5, 2, 'z')]);
    expect(tracker.state.runs).toEqual([run(5)]); // the next write replaces them
    expect(tracker.state.generation).toBe(2);
  });

  it('untilCleared: marks add up, earlier runs follow later edits, and a run whose lines a later write deleted is dropped', () => {
    const { tracker } = setup('untilCleared');
    tracker.hostWrite([run(3), run(10)], [edit(3, 1, 3, 2, 'x'), edit(10, 1, 10, 2, 'y')]);
    // The next write adds two lines above everything and deletes the second run's line.
    tracker.hostWrite([run(1, 2)], [edit(1, 1, 1, 1, 'a\nb\n'), edit(10, 1, 11, 1, '')]);
    expect(tracker.state.runs).toEqual([run(1, 2), run(5)]); // the first run moved from line 3 to 5; the second is gone
    expect(tracker.state.fresh).toEqual([run(1, 2)]);
    expect(tracker.count).toBe(2);
    tracker.clear();
    expect(tracker.state.runs).toEqual([]);
    expect(tracker.count).toBe(0);
  });

  it('untilCleared: runs that touch merge into one place', () => {
    const { tracker } = setup('untilCleared');
    tracker.hostWrite([run(4)], [edit(4, 1, 4, 2, 'x')]);
    tracker.hostWrite([run(5)], [edit(5, 1, 5, 2, 'y')]);
    expect(tracker.state.runs).toEqual([run(4, 5)]);
  });

  it('fade: the flash alone. The runs go after 1.8 s and nothing is counted', () => {
    const { tracker, writes } = setup('fade');
    tracker.hostWrite([run(3)], [edit(3, 1, 3, 2, 'x')]);
    expect(tracker.state.runs).toEqual([run(3)]);
    expect(tracker.count).toBe(0);
    expect(writes).toEqual([1]);
    vi.advanceTimersByTime(1801);
    expect(tracker.state.runs).toEqual([]);
  });

  it('other host edits move the marks (an accepted hunk, Replace in Files)', () => {
    const { tracker } = setup();
    tracker.hostWrite([run(5)], [edit(5, 1, 5, 2, 'x')]);
    tracker.hostEdit([edit(1, 1, 1, 1, 'new\n')]);
    expect(tracker.state.runs).toEqual([run(6)]);
  });

  it('the user typing: the raw view loses its marks, the rendered view keeps the marks of untouched lines, touched ones go', () => {
    const { tracker } = setup();
    tracker.hostWrite([run(3), run(8)], [edit(3, 1, 3, 2, 'x'), edit(8, 1, 8, 2, 'y')]);
    tracker.userEdit([edit(3, 2, 3, 2, 'q')], true);
    expect(tracker.state.rawVisible).toBe(false);
    expect(tracker.state.runs).toEqual([run(8)]);
    tracker.userEdit([edit(1, 1, 1, 1, '\n')], true);
    expect(tracker.state.runs).toEqual([run(9)]);
    // The next write shows the raw marks again.
    tracker.hostWrite([run(2)], [edit(2, 1, 2, 2, 'z')]);
    expect(tracker.state.rawVisible).toBe(true);
  });

  it('the user typing in a document without a rendered view clears every mark', () => {
    const { tracker } = setup();
    tracker.hostWrite([run(3), run(8)], [edit(3, 1, 3, 2, 'x'), edit(8, 1, 8, 2, 'y')]);
    tracker.userEdit([edit(1, 1, 1, 1, 'x')], false);
    expect(tracker.state.runs).toEqual([]);
    expect(tracker.count).toBe(0);
  });

  it('switching to fade drops steady marks but lets a flash that is playing end', () => {
    const { tracker } = setup();
    tracker.hostWrite([run(3)], [edit(3, 1, 3, 2, 'x')]);
    vi.advanceTimersByTime(2000);
    tracker.setMode('fade');
    expect(tracker.state.runs).toEqual([]);
    tracker.hostWrite([run(4)], [edit(4, 1, 4, 2, 'x')]);
    tracker.setMode('untilCleared');
    expect(tracker.state.runs).toEqual([run(4)]);
  });

  it('clear and reset send nothing when there is nothing marked', () => {
    const { tracker, states } = setup();
    tracker.clear();
    tracker.reset();
    expect(states).toEqual([]);
  });
});
