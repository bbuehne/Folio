/**
 * Lasting change marks (folio-d64.2.1, ADR 0834, extends ADR 0352, 0353, 0355). What an outside write changed stays marked
 * per the `editor.changeMarks` setting; this module is the state and the pure parts of it: no Monaco, no DOM, no bridge.
 *
 * The marks are line runs (the same runs as ADR 0355). Raw lines and rendered blocks / table rows are drawn from them, so the
 * two views cannot disagree. A run is kept valid across later edits by mapping its two edges through the edits.
 */
import type { ChangeMarksMode, TextEdit } from '../bridge/protocol';
import { CHANGE_HIGHLIGHT_MS, type LineRange } from './changedRegions';

/** What the views draw. Immutable; a new object for every change. */
export interface MarksState {
  /** Every marked run, sorted and merged. In `fade` mode only the run of the last write while its flash lasts. */
  readonly runs: readonly LineRange[];
  /** The runs of the newest write while its 1.8 s fade plays (`untilNextWrite`, `untilCleared`); then empty. */
  readonly fresh: readonly LineRange[];
  /** False after the user typed: the raw view draws nothing then, the rendered view keeps the marks of untouched blocks. */
  readonly rawVisible: boolean;
  readonly mode: ChangeMarksMode;
  /** Bumped by every outside write. */
  readonly generation: number;
}

export const EMPTY_MARKS: MarksState = { runs: [], fresh: [], rawVisible: true, mode: 'untilNextWrite', generation: 0 };

export const DEFAULT_CHANGE_MARKS_MODE: ChangeMarksMode = 'untilNextWrite';

/** Merges runs into sorted, non-adjacent runs. */
export function mergeRuns(runs: readonly LineRange[]): LineRange[] {
  const sorted = [...runs].sort((a, b) => a.start - b.start || a.end - b.end);
  const merged: LineRange[] = [];
  for (const run of sorted) {
    const previous = merged[merged.length - 1];
    if (previous !== undefined && run.start <= previous.end + 1) merged[merged.length - 1] = { start: previous.start, end: Math.max(previous.end, run.end) };
    else merged.push(run);
  }

  return merged;
}

interface Pos {
  line: number;
  col: number;
}

const compare = (a: Pos, b: Pos): number => a.line - b.line || a.col - b.col;

interface NormalizedEdit {
  readonly a: Pos;
  readonly b: Pos;
  readonly text: string;
  /** Line breaks in `text`. */
  readonly added: number;
  /** Length of the text after its last line break (all of it when there is none). */
  readonly lastLength: number;
}

function normalize(edit: TextEdit): NormalizedEdit {
  const text = edit.text;
  let added = 0;
  let lastBreak = -1;
  for (let i = 0; i < text.length; i++) {
    const c = text.charCodeAt(i);
    if (c === 10 || c === 13) {
      if (c === 13 && text.charCodeAt(i + 1) === 10) i++;
      added++;
      lastBreak = i;
    }
  }

  return {
    a: { line: edit.range.startLine, col: edit.range.startColumn },
    b: { line: edit.range.endLine, col: edit.range.endColumn },
    text,
    added,
    lastLength: text.length - (lastBreak + 1),
  };
}

/** Where the text of `e` ends after the edit. */
function endOfInserted(e: NormalizedEdit): Pos {
  return e.added === 0 ? { line: e.a.line, col: e.a.col + e.text.length } : { line: e.a.line + e.added, col: e.lastLength + 1 };
}

/**
 * Maps one position through edits (ranges in the text before, not overlapping), applied last to first so every range stays
 * valid. `edge` says how a position that sits on an edit's boundary or inside its replaced text moves: a run's start stays
 * before replaced text and moves behind inserted text; a run's end stays before text inserted at it and grows over text that
 * replaced what it was inside of.
 */
function mapPosition(position: Pos, edge: 'start' | 'end', edits: readonly NormalizedEdit[]): Pos {
  let p = position;
  for (const e of edits) {
    const toA = compare(p, e.a);
    if (toA < 0) continue;
    if (toA === 0) {
      if (edge === 'start' && compare(e.a, e.b) === 0 && e.text.length > 0) p = endOfInserted(e);
      continue;
    }

    if (compare(p, e.b) < 0) {
      p = edge === 'start' ? e.a : endOfInserted(e);
      continue;
    }

    const line = p.line + e.added - (e.b.line - e.a.line);
    const col = p.line === e.b.line ? (e.added === 0 ? e.a.col + e.text.length : e.lastLength + 1) + (p.col - e.b.col) : p.col;
    p = { line, col };
  }

  return p;
}

/** True when `edit` changes a line of `run`: the lines it replaces, ending at column 1 of a later line not counting that line. */
function touches(run: LineRange, e: NormalizedEdit): boolean {
  const lastLine = e.b.col === 1 && e.b.line > e.a.line ? e.b.line - 1 : e.b.line;
  return e.a.line <= run.end && lastLine >= run.start;
}

/**
 * Where `runs` (lines of the text before) are after `edits` (ranges in the text before, non-overlapping, any order).
 * A run whose lines were all deleted is gone. With `dropTouched` (the user's own typing) a run an edit changes is gone too.
 */
export function mapRunsThroughEdits(runs: readonly LineRange[], edits: readonly TextEdit[], dropTouched = false): LineRange[] {
  if (edits.length === 0) return [...runs];
  const normalized = edits.map(normalize).sort((x, y) => compare(y.a, x.a) || compare(y.b, x.b));
  const out: LineRange[] = [];
  for (const run of runs) {
    if (dropTouched && normalized.some((e) => touches(run, e))) continue;
    const start = mapPosition({ line: run.start, col: 1 }, 'start', normalized);
    const end = mapPosition({ line: run.end + 1, col: 1 }, 'end', normalized);
    if (compare(end, start) <= 0) continue;
    const last = end.col === 1 ? end.line - 1 : end.line;
    if (last < start.line) continue;
    out.push({ start: start.line, end: last });
  }

  return mergeRuns(out);
}

/**
 * The run F8 (`dir` 1) or Shift+F8 (-1) goes to from `line`, wrapping: the first run starting below `line`, or for previous
 * the last run ending above it. Undefined when there are no runs.
 */
export function stepRun(runs: readonly LineRange[], line: number, dir: 1 | -1): LineRange | undefined {
  if (runs.length === 0) return undefined;
  if (dir === 1) return runs.find((r) => r.start > line) ?? runs[0];
  for (let i = runs.length - 1; i >= 0; i--) {
    const run = runs[i];
    if (run !== undefined && run.end < line) return run;
  }

  return runs[runs.length - 1];
}

/**
 * The index of the mark F8 (`dir` 1) or Shift+F8 (-1) goes to among `tops` (marks in document order, their top edges in px
 * relative to the view's top). `current` is the mark navigated to last, when it is still there; without it the view's top
 * decides: next is the first mark below the top edge, previous the last one above it. Wraps.
 */
export function stepMark(tops: readonly number[], current: number | undefined, dir: 1 | -1, slack = 2): number | undefined {
  const n = tops.length;
  if (n === 0) return undefined;
  if (current !== undefined && current >= 0 && current < n) return (current + dir + n) % n;
  if (dir === 1) {
    const i = tops.findIndex((t) => t > slack);
    return i === -1 ? 0 : i;
  }

  for (let i = n - 1; i >= 0; i--) if ((tops[i] ?? 0) < -slack) return i;
  return n - 1;
}

/** A block of the rendered view, by the source lines it covers (document order). */
export interface BlockLines {
  readonly start: number;
  readonly end: number;
}

/**
 * Where the rendered view puts a "Content removed here" separator: the indexes `i` of the blocks that a separator goes in
 * front of. A run that shares a line with no block and lies between two blocks (blocks[i - 1] ends above it, blocks[i] starts
 * below it) marks a deletion there; two runs in one gap share one separator. Runs before the first or after the last block
 * mark nothing (there is no pair of blocks to put it between).
 */
export function separatorSlots(runs: readonly LineRange[], blocks: readonly BlockLines[]): number[] {
  const slots = new Set<number>();
  for (const run of runs) {
    // The first block that starts after the run's start; the run is in the gap before it unless a block covers part of it.
    const next = blocks.findIndex((b) => b.start > run.start);
    if (next <= 0) continue;
    const previous = blocks[next - 1];
    const following = blocks[next];
    if (previous === undefined || following === undefined) continue;
    if (previous.end >= run.start) continue; // inside the previous block: that block is marked
    if (run.end >= following.start) continue; // reaches the next block: that block is marked
    slots.add(next);
  }

  return [...slots].sort((a, b) => a - b);
}

export interface ChangeMarkTrackerOptions {
  /** The state changed (a new object). Called synchronously. */
  readonly onChange: (state: MarksState) => void;
  /** An outside write marked `places` runs (the live announcement, once per write). */
  readonly onWrite?: (places: number) => void;
  readonly settleMs?: number;
  readonly setTimer?: (fn: () => void, ms: number) => unknown;
  readonly clearTimer?: (handle: unknown) => void;
}

/**
 * The marks of the open document. Fed with the edits the page sees: outside writes (`hostWrite`), other host edits
 * (`hostEdit`) and the user's own (`userEdit`).
 */
export class ChangeMarkTracker {
  readonly #options: ChangeMarkTrackerOptions;
  #state: MarksState = EMPTY_MARKS;
  #timer: unknown;

  constructor(options: ChangeMarkTrackerOptions) {
    this.#options = options;
  }

  get state(): MarksState {
    return this.#state;
  }

  /** How many places the marks cover now. Always 0 in `fade` mode: nothing stays to count. */
  get count(): number {
    return this.#state.mode === 'fade' ? 0 : this.#state.runs.length;
  }

  setMode(mode: ChangeMarksMode): void {
    if (mode === this.#state.mode) return;
    const stillFlashing = this.#timer !== undefined;
    // `fade` keeps nothing: the flash that may be playing is left to end, anything older goes now.
    const keep = mode !== 'fade' || stillFlashing;
    this.#set({ ...this.#state, mode, runs: keep ? this.#state.runs : [], fresh: keep ? this.#state.fresh : [] });
  }

  /**
   * A `doc.applyEdits` with `highlight: true`: `written` are the lines it changed (text after it), `edits` what it did.
   * Earlier marks are replaced (`untilNextWrite`, `fade`) or mapped through the edits and kept (`untilCleared`).
   */
  hostWrite(written: readonly LineRange[], edits: readonly TextEdit[]): void {
    this.#cancelTimer();
    const before = this.#state;
    const kept = before.mode === 'untilCleared' ? mapRunsThroughEdits(before.runs, edits) : [];
    const merged = mergeRuns([...kept, ...written]);
    this.#set({ ...before, runs: merged, fresh: [...written], rawVisible: true, generation: before.generation + 1 });
    if (written.length > 0) this.#armSettle();
    this.#options.onWrite?.(written.length);
  }

  /** Another host edit (an accepted hunk, Replace in Files): the marks follow the text. */
  hostEdit(edits: readonly TextEdit[]): void {
    if (this.#state.runs.length === 0) return;
    this.#set({ ...this.#state, runs: mapRunsThroughEdits(this.#state.runs, edits), fresh: mapRunsThroughEdits(this.#state.fresh, edits) });
  }

  /**
   * The user typed, pasted, undid or redid (`edits` in the text before). The raw view loses its marks (ADR 0834); the rendered
   * view keeps those of blocks the edit did not touch. A document without a rendered view keeps nothing.
   */
  userEdit(edits: readonly TextEdit[], hasRenderedView: boolean): void {
    const state = this.#state;
    if (state.runs.length === 0 && !state.rawVisible) return;
    if (!hasRenderedView) {
      this.clear();
      return;
    }

    this.#set({ ...state, rawVisible: false, runs: mapRunsThroughEdits(state.runs, edits, true), fresh: mapRunsThroughEdits(state.fresh, edits, true) });
  }

  /** Escape, "Clear change marks", Revert: no marks. */
  clear(): void {
    this.#cancelTimer();
    if (this.#state.runs.length === 0 && this.#state.fresh.length === 0 && this.#state.rawVisible) return;
    this.#set({ ...this.#state, runs: [], fresh: [], rawVisible: true });
  }

  /** A document was opened or closed: no marks, no event when there were none. */
  reset(): void {
    this.clear();
  }

  #armSettle(): void {
    const set = this.#options.setTimer ?? ((fn, ms): unknown => setTimeout(fn, ms));
    this.#timer = set(() => {
      this.#timer = undefined;
      const s = this.#state;
      this.#set(s.mode === 'fade' ? { ...s, runs: [], fresh: [] } : { ...s, fresh: [] });
    }, this.#options.settleMs ?? CHANGE_HIGHLIGHT_MS);
  }

  #cancelTimer(): void {
    if (this.#timer === undefined) return;
    const clear = this.#options.clearTimer ?? ((h): void => {
      clearTimeout(h as ReturnType<typeof setTimeout>);
    });
    clear(this.#timer);
    this.#timer = undefined;
  }

  #set(next: MarksState): void {
    this.#state = next;
    this.#options.onChange(next);
  }
}
