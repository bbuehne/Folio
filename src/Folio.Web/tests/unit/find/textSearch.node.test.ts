/**
 * The find bar's matching rules (folio-6ov, ADR 0824). Runs in the node environment: the module has no DOM and no Monaco.
 */
import { describe, expect, it } from 'vitest';
import { BLOCK_SEPARATOR, MAX_MATCHES, TextIndex, buildPattern, findMatches, firstAtOrBelow, formatCount, stepIndex, type FindOptions } from '../../../src/find/textSearch';

const ANY: FindOptions = { matchCase: false, wholeWord: false };
const CASE: FindOptions = { matchCase: true, wholeWord: false };
const WORD: FindOptions = { matchCase: false, wholeWord: true };

const texts = (text: string, query: string, options = ANY): string[] => findMatches(text, query, options).matches.map((m) => text.slice(m.start, m.end));

describe('buildPattern', () => {
  it('finds nothing for an empty or white-space query', () => {
    expect(buildPattern('', ANY)).toBeUndefined();
    expect(buildPattern('   ', ANY)).toBeUndefined();
    expect(buildPattern(BLOCK_SEPARATOR, ANY)).toBeUndefined();
  });

  it('takes every character literally, regular expression syntax included', () => {
    const text = 'a.b a*b (x) [y] {z} c|d e^f $g h\\i j/k l-m n?o p+q';
    for (const q of ['a.b', 'a*b', '(x)', '[y]', '{z}', 'c|d', 'e^f', '$g', 'h\\i', 'j/k', 'l-m', 'n?o', 'p+q']) {
      expect(texts(text, q)).toEqual([q]);
    }

    expect(texts('axb', 'a.b')).toEqual([]);
  });
});

describe('findMatches', () => {
  it('ignores case unless Match case is on', () => {
    expect(texts('Alpha alpha ALPHA', 'alpha')).toEqual(['Alpha', 'alpha', 'ALPHA']);
    expect(texts('Alpha alpha ALPHA', 'alpha', CASE)).toEqual(['alpha']);
    expect(texts('Ärger ärger', 'ÄRGER')).toEqual(['Ärger', 'ärger']);
  });

  it('matches whole words only with Whole word, Unicode letters and digits included', () => {
    expect(texts('cat concat cat_x cats cat.', 'cat', WORD)).toEqual(['cat', 'cat']);
    expect(texts('über übermut', 'über', WORD)).toEqual(['über']);
    expect(texts('v2 v22', 'v2', WORD)).toEqual(['v2']);
    // An edge that is not part of a word is not constrained: "cat." may be followed by anything.
    expect(texts('cat.x', 'cat.', WORD)).toEqual(['cat.']);
  });

  it('lets a run of white space match any run of white space (soft breaks and non-breaking spaces render as spaces)', () => {
    expect(texts('hello\nworld hello world hello   world', 'hello world')).toEqual(['hello\nworld', 'hello world', 'hello   world']);
  });

  it('never matches across blocks', () => {
    const index = new TextIndex([
      { text: 'end of one', block: 1 },
      { text: 'start of two', block: 2 },
    ]);
    expect(index.text).toBe(`end of one${BLOCK_SEPARATOR}start of two`);
    expect(texts(index.text, 'one start')).toEqual([]);
    expect(texts(index.text, 'onestart')).toEqual([]);
  });

  it('stops at the limit and says it did', () => {
    const many = 'a '.repeat(MAX_MATCHES + 5);
    const { matches, truncated } = findMatches(many, 'a', ANY);
    expect(matches).toHaveLength(MAX_MATCHES);
    expect(truncated).toBe(true);
    expect(findMatches('a a', 'a', ANY, 5).truncated).toBe(false);
  });
});

describe('TextIndex', () => {
  // "Hello **bold** world" in one paragraph, then a table cell.
  const pieces = [
    { text: 'Hello ', block: 1 },
    { text: 'bo', block: 1 },
    { text: 'ld', block: 1 },
    { text: ' world', block: 1 },
    { text: 'cell', block: 2 },
  ];
  const index = new TextIndex(pieces);

  it('joins the pieces of one block directly, so a match crosses inline elements', () => {
    expect(index.text).toBe(`Hello bold world${BLOCK_SEPARATOR}cell`);
    const [match] = findMatches(index.text, 'o bold w', ANY).matches;
    expect(match).toBeDefined();
    if (match === undefined) return;
    expect(index.locate(match.start)).toEqual({ piece: 0, offset: 4 });
    expect(index.locate(match.end, true)).toEqual({ piece: 3, offset: 2 });
  });

  it('puts a start at a piece boundary into the next piece and an end into the previous one', () => {
    const start = index.text.indexOf('bold');
    expect(index.locate(start)).toEqual({ piece: 1, offset: 0 });
    expect(index.locate(start + 2, true)).toEqual({ piece: 1, offset: 2 });
    expect(index.locate(start + 2)).toEqual({ piece: 2, offset: 0 });
  });

  it('places nothing on a separator or out of range', () => {
    const separator = index.text.indexOf(BLOCK_SEPARATOR);
    expect(index.locate(separator)).toBeUndefined();
    expect(index.locate(-1)).toBeUndefined();
    expect(index.locate(index.text.length + 1, true)).toBeUndefined();
    expect(index.locate(index.text.length, true)).toEqual({ piece: 4, offset: 4 });
    expect(new TextIndex([]).text).toBe('');
  });
});

describe('navigation and count', () => {
  it('wraps at both ends', () => {
    expect(stepIndex(0, 3, true)).toBe(1);
    expect(stepIndex(2, 3, true)).toBe(0);
    expect(stepIndex(0, 3, false)).toBe(2);
    expect(stepIndex(-1, 3, true)).toBe(0);
    expect(stepIndex(-1, 3, false)).toBe(2);
    expect(stepIndex(0, 0, true)).toBe(-1);
  });

  it('starts at the first match at or below the top of the view', () => {
    expect(firstAtOrBelow([10, 200, 400], 150)).toBe(1);
    expect(firstAtOrBelow([10, 200, 400], 500)).toBe(0);
    expect(firstAtOrBelow([], 0)).toBe(-1);
  });

  it('shows "3 of 12", "No results" or nothing', () => {
    expect(formatCount('x', 2, 12, false)).toBe('3 of 12');
    expect(formatCount('x', 0, 0, false)).toBe('No results');
    expect(formatCount('x', 4, MAX_MATCHES, true)).toBe(`5 of ${String(MAX_MATCHES)}+`);
    expect(formatCount('', -1, 0, false)).toBe('');
    expect(formatCount('  ', -1, 0, false)).toBe('');
  });
});
