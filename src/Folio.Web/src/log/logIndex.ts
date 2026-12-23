/**
 * Where the lines of a log start and which level each has, and which lines a filter keeps (folio-d64.8, ADR 0874). DOM-free.
 *
 * An index is never changed. A new text gives a new index that takes over what the old one knows about the lines both texts begin with, so
 * text added at the end costs only the added lines, and a rewritten or shortened text is read again from the first line that differs. What
 * the texts share is found by comparing them, not assumed.
 *
 * Both jobs are generators that yield every so often; {@link runSliced} runs them in short slices and can stop them.
 * Memory: five bytes per line and four per line a filter keeps, beside the text itself.
 */
import { displayText } from './display';
import { fieldMatches, levelOfJsonLine, summarize } from './jsonLine';
import { type Level, LEVEL_DEBUG, LEVEL_ERROR, LEVEL_INFO, LEVEL_NONE, LEVEL_TRACE, LEVEL_WARN, levelOfText, startsWithTime } from './levels';

export type LogKind = 'log' | 'jsonl';

/** The kind of log a document's language is, or undefined. */
export function logKindOf(languageId: string): LogKind | undefined {
  const id = languageId.trim().toLowerCase();
  return id === 'log' || id === 'jsonl' ? id : undefined;
}

const LEVEL_MASK = 7;
const CONTINUES = 8;
/** A job yields after this many lines or characters, whichever comes first. */
const YIELD_LINES = 64;
const YIELD_CHARS = 32_768;

export class LogIndex {
  readonly kind: LogKind;
  readonly text: string;
  readonly #starts: Uint32Array;
  readonly #levels: Uint8Array;
  /** The number of lines. The empty line after a last line break is not one. */
  readonly count: number;
  /** How many lines at the start are the same, level included, as in the index this one was made from. */
  readonly shared: number;

  constructor(kind: LogKind, text = '', starts = new Uint32Array(0), levels = new Uint8Array(0), count = 0, shared = 0) {
    this.kind = kind;
    this.text = text;
    this.#starts = starts;
    this.#levels = levels;
    this.count = count;
    this.shared = shared;
  }

  /** Line `i` (from 0), without its line break. */
  line(i: number): string {
    const start = this.#starts[i];
    if (start === undefined || i >= this.count) return '';
    const next = i + 1 < this.count ? (this.#starts[i + 1] ?? 0) - 1 : this.text.endsWith('\n') ? this.text.length - 1 : this.text.length;
    return this.text.slice(start, next);
  }

  /** The length of line `i`, about: its line break may be counted. */
  lengthOf(i: number): number {
    return (i + 1 < this.count ? (this.#starts[i + 1] ?? 0) : this.text.length) - (this.#starts[i] ?? 0);
  }

  /** Where line `i` starts in the text. */
  offsetOf(i: number): number {
    return this.#starts[i] ?? this.text.length;
  }

  level(i: number): Level {
    return ((this.#levels[i] ?? 0) & LEVEL_MASK) as Level;
  }

  /** True when the line names no level and was counted to the entry above it. */
  continues(i: number): boolean {
    return ((this.#levels[i] ?? 0) & CONTINUES) !== 0;
  }

  /** The line that holds the character at `offset`. */
  lineAt(offset: number): number {
    return Math.max(0, upperBound(this.#starts, this.count, offset) - 1);
  }

  /** Copies of what is known about the first `lines` lines, with room for more. */
  take(lines: number, room: number): { starts: Uint32Array<ArrayBuffer>; levels: Uint8Array<ArrayBuffer> } {
    const starts = new Uint32Array(lines + room);
    const levels = new Uint8Array(lines + room);
    starts.set(this.#starts.subarray(0, lines));
    levels.set(this.#levels.subarray(0, lines));
    return { starts, levels };
  }
}

/** The number of the first `count` entries of the sorted `list` that are at most `value`. */
export function upperBound(list: Uint32Array, count: number, value: number): number {
  let lo = 0;
  let hi = count;
  while (lo < hi) {
    const mid = (lo + hi) >>> 1;
    if ((list[mid] ?? 0) <= value) lo = mid + 1;
    else hi = mid;
  }

  return lo;
}

/** How many characters `a` and `b` have in common at the start. Exact; one comparison when `b` only adds to `a`. */
export function commonPrefix(a: string, b: string): number {
  if (b.startsWith(a)) return a.length;
  let lo = 0;
  let hi = Math.min(a.length, b.length);
  while (lo < hi) {
    const mid = (lo + hi + 1) >>> 1;
    if (b.startsWith(a.slice(lo, mid), lo)) lo = mid;
    else hi = mid - 1;
  }

  return lo;
}

/** Reads `text` (line breaks: `\n`) into an index, from what `previous` knows about the same start. */
export function* buildIndex(kind: LogKind, text: string, previous?: LogIndex): Generator<undefined, LogIndex> {
  let line = 0;
  let at = 0;
  if (previous?.kind === kind && previous.count > 0) {
    // The line the difference is in may have been longer or shorter: it is read again.
    const prefix = commonPrefix(previous.text, text);
    line = previous.lineAt(prefix);
    // The old text ended with a line break and the new one goes on after it: that last line is whole.
    if (line === previous.count - 1 && prefix === previous.text.length && previous.text.endsWith('\n')) line++;
  }

  const shared = line;
  const room = 256 + Math.ceil((text.length - at) / 256);
  let { starts, levels } = (previous ?? new LogIndex(kind)).take(line, room);
  if (previous !== undefined && line > 0) at = line < previous.count ? previous.offsetOf(line) : previous.text.length;

  let sinceLines = 0;
  let sinceChars = 0;
  while (at < text.length) {
    const lineBreak = text.indexOf('\n', at);
    const end = lineBreak < 0 ? text.length : lineBreak;
    if (line === starts.length) {
      const biggerStarts = new Uint32Array(starts.length * 2);
      biggerStarts.set(starts);
      starts = biggerStarts;
      const biggerLevels = new Uint8Array(levels.length * 2);
      biggerLevels.set(levels);
      levels = biggerLevels;
    }

    starts[line] = at;
    levels[line] = lineLevel(kind, text.slice(at, end), line > 0 ? (levels[line - 1] ?? 0) & LEVEL_MASK : LEVEL_NONE);
    line++;
    sinceLines++;
    sinceChars += end - at;
    at = end + 1;
    if (sinceLines >= YIELD_LINES || sinceChars >= YIELD_CHARS) {
      sinceLines = 0;
      sinceChars = 0;
      yield;
    }
  }

  return new LogIndex(kind, text, starts, levels, line, shared);
}

/** The level byte of a line: its own, or that of the entry above it when it goes on with that entry. */
function lineLevel(kind: LogKind, line: string, above: number): number {
  if (kind === 'jsonl') return levelOfJsonLine(line); // every line is a record of its own
  const shown = displayText(line);
  const own = levelOfText(shown);
  if (own !== LEVEL_NONE || above === LEVEL_NONE || startsWithTime(shown)) return own;
  return above | CONTINUES;
}

// ---- Filter -------------------------------------------------------------------------------------

/** `error` to `debug`: that level and the more serious ones. `none`: the lines without a level. */
export type LevelChoice = 'all' | 'error' | 'warn' | 'info' | 'debug' | 'none';

export interface LogFilter {
  readonly text: string;
  readonly level: LevelChoice;
  /** `.jsonl` only. */
  readonly field: string;
  readonly value: string;
}

export const NO_FILTER: LogFilter = { text: '', level: 'all', field: '', value: '' };

const LOWEST: Readonly<Record<Exclude<LevelChoice, 'none'>, Level>> = { all: LEVEL_TRACE, error: LEVEL_ERROR, warn: LEVEL_WARN, info: LEVEL_INFO, debug: LEVEL_DEBUG };

export function isFiltering(filter: LogFilter): boolean {
  return filter.text !== '' || filter.level !== 'all' || filter.field.trim() !== '';
}

export function sameFilter(a: LogFilter, b: LogFilter): boolean {
  return a.text === b.text && a.level === b.level && a.field === b.field && a.value === b.value;
}

/** What a filter keeps: the kept lines in order, or undefined for all lines. */
export interface FilterResult {
  readonly index: LogIndex;
  readonly filter: LogFilter;
  readonly lines: Uint32Array | undefined;
  /** Lines that fit the rest of the filter and were left out only because they have no level. */
  readonly withoutLevel: number;
}

/** True when the line has `text` (lower case) in it, as it is written or as its row shows it. */
function textMatches(kind: LogKind, line: string, text: string): boolean {
  const shown = displayText(line);
  if (kind === 'log') return shown.toLowerCase().includes(text);
  if (line.toLowerCase().includes(text)) return true;
  // The row shows the message without its JSON escapes, and a line that is not JSON without terminal codes.
  return (line.includes('\\') || shown !== line) && summarize(line).text.toLowerCase().includes(text);
}

/** A test of line `i` for the text and field parts of `filter`. */
function matcher(index: LogIndex, filter: LogFilter): (i: number) => boolean {
  const text = filter.text.toLowerCase();
  const field = index.kind === 'jsonl' ? filter.field.trim().toLowerCase() : '';
  const value = filter.value.toLowerCase();
  return (i) => {
    if (text === '' && field === '') return true;
    const line = index.line(i);
    if (text !== '' && !textMatches(index.kind, line, text)) return false;

    return field === '' || fieldMatches(line, field, value);
  };
}

/** The lines of `index` that `filter` keeps. Lines `previous` has judged by the same filter are not looked at again. */
export function* filterLines(index: LogIndex, filter: LogFilter, previous?: FilterResult): Generator<undefined, FilterResult> {
  if (!isFiltering(filter)) return { index, filter, lines: undefined, withoutLevel: 0 };
  const matches = matcher(index, filter);
  const byLevel = filter.level !== 'all' && filter.level !== 'none';
  let from = 0;
  let count = 0;
  let withoutLevel = 0;
  let lines = new Uint32Array(1024);
  if (previous?.lines !== undefined && sameFilter(previous.filter, filter)) {
    from = previous.index === index ? index.count : index.shared;
    count = from === 0 ? 0 : upperBound(previous.lines, previous.lines.length, from - 1);
    lines = new Uint32Array(count + 1024);
    lines.set(previous.lines.subarray(0, count));
    if (byLevel && from > 0) {
      // The old count, less what it counted in the lines that are looked at again (after an append: the last one, or none).
      withoutLevel = previous.withoutLevel;
      const matched = matcher(previous.index, filter);
      for (let i = from; i < previous.index.count; i++) {
        if (previous.index.level(i) === LEVEL_NONE && matched(i)) withoutLevel--;
        if (i % YIELD_LINES === 0) yield;
      }
    }
  }

  let sinceLines = 0;
  let sinceChars = 0;
  for (let i = from; i < index.count; i++) {
    const level = index.level(i);
    const levelOk = filter.level === 'all' || (filter.level === 'none' ? level === LEVEL_NONE : level >= LOWEST[filter.level]);
    if (byLevel && level === LEVEL_NONE) {
      if (matches(i)) withoutLevel++;
    } else if (levelOk && matches(i)) {
      if (count === lines.length) {
        const bigger = new Uint32Array(lines.length * 2);
        bigger.set(lines);
        lines = bigger;
      }

      lines[count++] = i;
    }

    sinceLines++;
    sinceChars += index.lengthOf(i);
    if (sinceLines >= YIELD_LINES || sinceChars >= YIELD_CHARS) {
      sinceLines = 0;
      sinceChars = 0;
      yield;
    }
  }

  return { index, filter, lines: lines.subarray(0, count), withoutLevel };
}

// ---- Slices -------------------------------------------------------------------------------------

export interface Slicing {
  /** Work per slice, in milliseconds. */
  readonly budgetMs: number;
  readonly now: () => number;
  readonly yieldToHost: () => Promise<void>;
}

/** Runs `job` in slices. Resolves with its result, or undefined once `cancelled` says so (asked after each pause). */
export async function runSliced<T>(job: Generator<undefined, T>, slicing: Slicing, cancelled: () => boolean): Promise<T | undefined> {
  let end = slicing.now() + slicing.budgetMs;
  for (;;) {
    const step = job.next();
    if (step.done === true) return step.value;
    if (slicing.now() < end) continue;
    await slicing.yieldToHost();
    if (cancelled()) return undefined;
    end = slicing.now() + slicing.budgetMs;
  }
}
