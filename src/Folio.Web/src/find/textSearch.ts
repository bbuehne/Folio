/**
 * The matching rules of the preview's find bar (folio-6ov, ADR 0824). Pure: no DOM, no Monaco, no bridge, so it is unit
 * tested on strings. `previewFind.ts` turns the rendered view into `TextPiece`s and the matches back into DOM ranges.
 *
 * - The rendered text is a list of pieces (one per text node). Pieces of the same block (paragraph, list item, table cell,
 *   heading, code block line run) are joined directly, so a match may cross inline formatting (`**bold**` text, links, code
 *   spans, syntax-highlighting spans). Pieces of different blocks are joined with `BLOCK_SEPARATOR`, which no query can match,
 *   so a match never runs from one paragraph or cell into the next.
 * - The query is literal text. A run of white space in it matches any run of white space (soft line breaks and non-breaking
 *   spaces render as spaces). Case is ignored unless `matchCase`; "whole word" requires no letter, digit or underscore just
 *   before and after the match (Unicode-aware).
 */

/** Joins pieces of different blocks. A noncharacter: never in rendered text, never matched by a query or by `\s`. */
export const BLOCK_SEPARATOR = '￿';

/** At most this many matches are counted and highlighted; the count then says "10000+". */
export const MAX_MATCHES = 10000;

export interface FindOptions {
  readonly matchCase: boolean;
  readonly wholeWord: boolean;
}

/** One text node's text, and the block it belongs to (equal numbers: same block). */
export interface TextPiece {
  readonly text: string;
  readonly block: number;
}

/** A match as [start, end) offsets into `TextIndex.text`. */
export interface Match {
  readonly start: number;
  readonly end: number;
}

/** A position inside one piece. */
export interface PiecePosition {
  readonly piece: number;
  readonly offset: number;
}

const WORD_START = /^[\p{L}\p{N}\p{M}_]/u;
const WORD_END = /[\p{L}\p{N}\p{M}_]$/u;

/**
 * The regular expression for a query, or undefined when there is nothing to find (empty, or only white space).
 * Every character of the query is matched literally.
 */
export function buildPattern(query: string, options: FindOptions): RegExp | undefined {
  const cleaned = query.replaceAll(BLOCK_SEPARATOR, '');
  if (cleaned.trim() === '') return undefined;
  const body = cleaned
    .split(/\s+/u)
    .map((part) => part.replace(/[.*+?^${}()|[\]\\/]/gu, '\\$&')) // the syntax characters, the only escapes the u flag allows
    .join('\\s+');
  // Whole word only constrains an edge that is itself part of a word (a query ending in "." may be followed by anything).
  const before = options.wholeWord && WORD_START.test(cleaned) ? '(?<![\\p{L}\\p{N}\\p{M}_])' : '';
  const after = options.wholeWord && WORD_END.test(cleaned) ? '(?![\\p{L}\\p{N}\\p{M}_])' : '';
  return new RegExp(`${before}${body}${after}`, options.matchCase ? 'gu' : 'giu');
}

/** The matches of `query` in `text`, in order, at most `limit`; `truncated` when there were more. */
export function findMatches(text: string, query: string, options: FindOptions, limit = MAX_MATCHES): { matches: Match[]; truncated: boolean } {
  const pattern = buildPattern(query, options);
  const matches: Match[] = [];
  if (pattern === undefined) return { matches, truncated: false };
  for (const m of text.matchAll(pattern)) {
    if (m[0].length === 0) continue; // cannot happen with a non-empty literal, kept for safety
    if (matches.length === limit) return { matches, truncated: true };
    matches.push({ start: m.index, end: m.index + m[0].length });
  }

  return { matches, truncated: false };
}

/** The rendered text of a list of pieces, and the way back from an offset to a piece. */
export class TextIndex {
  /** The pieces joined, with `BLOCK_SEPARATOR` between blocks. */
  readonly text: string;
  readonly #starts: number[] = [];
  readonly #lengths: number[] = [];

  constructor(pieces: readonly TextPiece[]) {
    let text = '';
    let block: number | undefined;
    for (const piece of pieces) {
      if (block !== undefined && piece.block !== block) text += BLOCK_SEPARATOR;
      block = piece.block;
      this.#starts.push(text.length);
      this.#lengths.push(piece.text.length);
      text += piece.text;
    }

    this.text = text;
  }

  /** Number of pieces. */
  get size(): number {
    return this.#starts.length;
  }

  /**
   * The piece and offset of `offset`. A start offset (`end` false) belongs to the piece it starts in; an end offset
   * (exclusive, `end` true) to the piece whose last character it follows, so a range never begins at the end of a node or
   * ends at the start of the next. Undefined outside every piece (on a separator, or out of range).
   */
  locate(offset: number, end = false): PiecePosition | undefined {
    let lo = 0;
    let hi = this.#starts.length - 1;
    while (lo <= hi) {
      const mid = (lo + hi) >> 1;
      const start = this.#starts[mid] ?? 0;
      const stop = start + (this.#lengths[mid] ?? 0);
      if (end ? offset <= start : offset < start) hi = mid - 1;
      else if (end ? offset > stop : offset >= stop) lo = mid + 1;
      else return { piece: mid, offset: offset - start };
    }

    return undefined;
  }
}

/** The index after (or before) `current` among `count` matches, wrapping at both ends; -1 when there are none. */
export function stepIndex(current: number, count: number, forward: boolean): number {
  if (count <= 0) return -1;
  if (current < 0 || current >= count) return forward ? 0 : count - 1;
  return (current + (forward ? 1 : -1) + count) % count;
}

/**
 * The match to start at: the first whose top is at or below `top` (the visible top of the view), so a new search starts where
 * the reader is, as a browser's does; the first match when every match is above. `tops` are in document order.
 */
export function firstAtOrBelow(tops: readonly number[], top: number): number {
  if (tops.length === 0) return -1;
  const index = tops.findIndex((t) => t >= top);
  return index < 0 ? 0 : index;
}

/** What the bar shows and reads out: "3 of 12", "No results", "3 of 10000+", or nothing before a query is typed. */
export function formatCount(query: string, current: number, count: number, truncated: boolean, options?: FindOptions): string {
  if (buildPattern(query, options ?? { matchCase: false, wholeWord: false }) === undefined) return '';
  if (count === 0) return 'No results';
  const total = truncated ? `${String(count)}+` : String(count);
  return current >= 0 ? `${String(current + 1)} of ${total}` : `${total} found`;
}
