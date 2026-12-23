import { describe, expect, it } from 'vitest';
import { cut, displayText } from '../../../src/log/display';
import { fieldMatches, levelOfJsonLine, prettyJson, readJsonLine, summarize } from '../../../src/log/jsonLine';
import { LEVEL_DEBUG, LEVEL_ERROR, LEVEL_INFO, LEVEL_NONE, LEVEL_TRACE, LEVEL_WARN, levelOfText, startsWithTime } from '../../../src/log/levels';
import { buildIndex, commonPrefix, type FilterResult, filterLines, type LogFilter, type LogIndex, type LogKind, NO_FILTER, runSliced } from '../../../src/log/logIndex';
import { MAX_ROWS, RowLayout, rowLimit } from '../../../src/log/rowLayout';

const ESC = '\u001b';

function run<T>(job: Generator<undefined, T>): T {
  for (;;) {
    const step = job.next();
    if (step.done === true) return step.value;
  }
}

const index = (kind: LogKind, text: string, previous?: LogIndex): LogIndex => run(buildIndex(kind, text, previous));
const lines = (i: LogIndex): string[] => Array.from({ length: i.count }, (_, n) => i.line(n));
const levels = (i: LogIndex): number[] => Array.from({ length: i.count }, (_, n) => i.level(n));
const filter = (i: LogIndex, f: Partial<LogFilter>, previous?: FilterResult): FilterResult => run(filterLines(i, { ...NO_FILTER, ...f }, previous));
const kept = (r: FilterResult): number[] => [...(r.lines ?? [])];

describe('displayText', () => {
  it('leaves out colour codes and other escape sequences', () => {
    expect(displayText(`${ESC}[1;31mERROR${ESC}[0m disk ${ESC}[38;2;1;2;3mfull${ESC}[K`)).toBe('ERROR disk full');
    expect(displayText(`a${ESC}]0;title\u0007b${ESC}]8;;https://evil.example${ESC}\\link${ESC}]8;;${ESC}\\c`)).toBe('ablinkc');
    expect(displayText('\u009b31mred')).toBe('red');
  });

  it('shows other control characters and hides nothing after an unfinished sequence', () => {
    expect(displayText('a\u0000b\u0008c\u007f')).toBe('a\u2400b\u2408c\u2421');
    expect(displayText(`x ${ESC}]0;never ends`)).toContain('0;never ends');
    expect(displayText('tab\tstays')).toBe('tab\tstays');
  });

  it('does not cut a surrogate pair in half', () => {
    expect(cut('ab\u{1f600}', 3)).toBe('ab');
    expect(cut('ab\u{1f600}', 4)).toBe('ab\u{1f600}');
  });
});

describe('levels of text lines', () => {
  it.each([
    ['2026-12-23 04:05:06 ERROR disk full', LEVEL_ERROR],
    ['2026-12-23 04:05:06,123 [warn] slow', LEVEL_WARN],
    ['[04:05:06 INF] started', LEVEL_INFO],
    ['fail: Folio.Server[0]', LEVEL_ERROR],
    ['time=12 level=debug msg=x', LEVEL_DEBUG],
    ['TRACE enter', LEVEL_TRACE],
    ['FATAL out of memory', LEVEL_ERROR],
    ['INFO handled ERROR page', LEVEL_INFO],
    ['no errors were found', LEVEL_NONE],
    ['the error was small', LEVEL_NONE],
    ['wrote ERROR.txt', LEVEL_NONE],
    [`${'x'.repeat(200)} ERROR`, LEVEL_NONE],
    ['constructor: toString', LEVEL_NONE],
  ])('%s', (line, level) => {
    expect(levelOfText(line)).toBe(level);
  });

  it('knows a time at the start', () => {
    expect(startsWithTime('[2026-12-23T04:05:06Z] x')).toBe(true);
    expect(startsWithTime('Dec 23 04:05:06 host x')).toBe(true);
    expect(startsWithTime('    at Folio.Run() in 2026-12-23')).toBe(false);
  });

  it('counts a stack trace to the entry above, and a line with its own time or nothing above to none', () => {
    const i = index('log', 'banner\n04:05:06 ERROR boom\n   at A()\n   at B()\n04:05:07 plain\n   more\n');
    expect(levels(i)).toEqual([LEVEL_NONE, LEVEL_ERROR, LEVEL_ERROR, LEVEL_ERROR, LEVEL_NONE, LEVEL_NONE]);
    expect([0, 1, 2, 3, 4, 5].map((n) => i.continues(n))).toEqual([false, false, true, true, false, false]);
  });
});

describe('JSON lines', () => {
  it('summarises the common names and falls back to the source', () => {
    expect(summarize('{"ts":1700000000.123456789,"level":"warn","msg":"hi\\nthere"}')).toEqual({ json: true, time: '1700000000.123456789', text: 'hi\u240athere' });
    expect(summarize('{"a": 1}')).toEqual({ json: true, time: '', text: '{"a": 1}' });
    expect(summarize('[1,2]')).toEqual({ json: true, time: '', text: '[1,2]' });
    expect(summarize('{"message":{"a":1}}').text).toBe('{"message":{"a":1}}');
  });

  it('shows a broken or half-written line as it is', () => {
    for (const line of ['{"level":"error","msg":"ha', 'not json', '{"a":1}}', '']) {
      expect(readJsonLine(line).kind).toBe('raw');
      expect(summarize(line)).toEqual({ json: false, time: '', text: line });
      expect(levelOfJsonLine(line)).toBe(LEVEL_NONE);
    }
  });

  it('reads the level from words and from pino numbers only', () => {
    expect(levelOfJsonLine('{"severity":"CRITICAL"}')).toBe(LEVEL_ERROR);
    expect(levelOfJsonLine('{"level":40}')).toBe(LEVEL_WARN);
    expect(levelOfJsonLine('{"level":4}')).toBe(LEVEL_NONE);
    expect(levelOfJsonLine('{"level":"info","level":"error"}')).toBe(LEVEL_ERROR);
    expect(levelOfJsonLine('{"msg":"level: error"}')).toBe(LEVEL_NONE);
    expect(levelOfJsonLine('{"n":{"level":"error"}}')).toBe(LEVEL_NONE);
  });

  it('prints big numbers, repeated keys and escapes from the source', () => {
    const line = '{"id":12345678901234567890,"id":1.10,"e":1E400,"s":"\\u0041\\"}","o":{},"l":[1,[]]}';
    expect(prettyJson(line, 10_000)).toEqual({
      complete: true,
      text: '{\n  "id": 12345678901234567890,\n  "id": 1.10,\n  "e": 1E400,\n  "s": "\\u0041\\"}",\n  "o": {},\n  "l": [\n    1,\n    []\n  ]\n}',
    });
  });

  it('changes nothing but the space between tokens', () => {
    const line = '{"a":[true,false,null,-0,0.10],"b":{"c":"x, y: {z}"},"a":"\\\\"}';
    const tokens = (s: string): string => s.replace(/\n */g, '').replace(/": /g, '":');
    expect(tokens(prettyJson(line, 10_000).text)).toBe(line);
  });

  it('stops at the limit, also for very deep nesting', () => {
    expect(prettyJson('[1,2,3,4,5]', 5).complete).toBe(false);
    const deep = `${'['.repeat(5000)}1${']'.repeat(5000)}`;
    const out = prettyJson(deep, 20_000);
    expect(out.complete).toBe(false);
    expect(out.text.length).toBeLessThan(45_000);
  });

  it.each([
    ['user', 'ann', true],
    ['user', '', true],
    ['missing', '', false],
    ['n', '12', true],
    ['n', '1', false],
    ['http.status', '500', true],
    ['http.status', '50', false],
    ['a.b', 'dotted', true],
    ['ok', 'true', true],
    ['none', 'null', true],
    ['r', 'first', true],
    ['r', 'second', true],
    ['big', '12345678901234567890', true],
    ['big', '12345678901234567891', false],
  ])('field %s = %s: %s', (field, value, expected) => {
    const line = '{"User":"Joanna","n":12,"http":{"status":500},"a.b":"dotted","ok":true,"none":null,"r":"first","r":"second","big":12345678901234567890}';
    expect(fieldMatches(line, field, value)).toBe(expected);
  });
});

describe('index', () => {
  it('has no row for the empty line after the last line break', () => {
    expect(index('log', '').count).toBe(0);
    expect(lines(index('log', 'a\n\nb\n'))).toEqual(['a', '', 'b']);
    expect(lines(index('log', 'a\nb'))).toEqual(['a', 'b']);
  });

  it('finds the common start', () => {
    expect(commonPrefix('abc', 'abcd')).toBe(3);
    expect(commonPrefix('abcd', 'abc')).toBe(3);
    expect(commonPrefix('abxd', 'abyd')).toBe(2);
    expect(commonPrefix('', 'a')).toBe(0);
  });

  it('keeps what it knows when text is added at the end', () => {
    const before = index('log', 'ERROR a\n at x\n');
    const after = index('log', 'ERROR a\n at x\n at y\nINFO b\n', before);
    expect(after.shared).toBe(2);
    expect(lines(after)).toEqual(['ERROR a', ' at x', ' at y', 'INFO b']);
    expect(levels(after)).toEqual([LEVEL_ERROR, LEVEL_ERROR, LEVEL_ERROR, LEVEL_INFO]);
  });

  it('reads a half-written last line again when the rest comes', () => {
    const before = index('jsonl', '{"level":"info"}\n{"level":"er');
    expect(levels(before)).toEqual([LEVEL_INFO, LEVEL_NONE]);
    const after = index('jsonl', '{"level":"info"}\n{"level":"error"}\n', before);
    expect(after.shared).toBe(1);
    expect(levels(after)).toEqual([LEVEL_INFO, LEVEL_ERROR]);
  });

  it('equals a fresh index after any change', () => {
    const texts = ['', 'a', 'a\n', 'a\nERROR b', 'a\nERROR b\nc\n', 'a\nERROR b\n', 'a\nINFO b\nc\n', 'x\n', '\n\n', 'a\nINFO b\nc\nd', 'INFO b\nc\nd', ''];
    let previous: LogIndex | undefined;
    for (const text of texts) {
      const next = index('log', text, previous);
      const fresh = index('log', text);
      expect(lines(next)).toEqual(lines(fresh));
      expect(levels(next)).toEqual(levels(fresh));
      if (previous !== undefined) for (let i = 0; i < next.shared; i++) expect(next.line(i)).toBe(previous.line(i));
      previous = next;
    }
  });
});

describe('filter', () => {
  const text = 'start\n04:00:01 ERROR Disk full\n   at Disk.Write()\n04:00:02 INFO ok\n04:00:03 WARN disk slow\n04:00:04 disk plain\n';

  it('finds text in any case, by what is shown', () => {
    expect(kept(filter(index('log', text), { text: 'DISK' }))).toEqual([1, 2, 4, 5]);
    expect(kept(filter(index('log', `a ${ESC}[31mre${ESC}[0md b`), { text: 'red' }))).toEqual([0]);
    expect(kept(filter(index('log', 'a.c\nabc'), { text: 'a.c' }))).toEqual([0]);
  });

  it('keeps the lines of an entry with its level and counts the ones without a level', () => {
    const errors = filter(index('log', text), { level: 'error' });
    expect(kept(errors)).toEqual([1, 2]);
    expect(errors.withoutLevel).toBe(2);
    expect(kept(filter(index('log', text), { level: 'warn' }))).toEqual([1, 2, 4]);
    expect(kept(filter(index('log', text), { level: 'none' }))).toEqual([0, 5]);
    expect(filter(index('log', text), { level: 'error', text: 'disk' }).withoutLevel).toBe(1);
  });

  it('gives the same result step by step as at once', () => {
    const texts = [text, `${text}half ERR`, `${text}half ERROR disk\nnext\n`, text, 'start\n04:00:01 INFO disk\n', `${text}disk`];
    for (const f of [{ text: 'disk' }, { level: 'error' as const }, { level: 'info' as const, text: 'disk' }, { level: 'none' as const }]) {
      let i: LogIndex | undefined;
      let r: FilterResult | undefined;
      for (const t of texts) {
        i = index('log', t, i);
        r = filter(i, f, r);
        const fresh = filter(index('log', t), f);
        expect(kept(r)).toEqual(kept(fresh));
        expect(r.withoutLevel).toBe(fresh.withoutLevel);
      }
    }
  });

  it('looks for text in a JSON line as written and as shown', () => {
    const i = index('jsonl', '{"msg":"say \\"hi\\"","id":7}\n{"msg":"no"}\n{"msg":"say');
    expect(kept(filter(i, { text: 'say "hi"' }))).toEqual([0]);
    expect(kept(filter(i, { text: '"id":7' }))).toEqual([0]);
    expect(kept(filter(i, { text: 'say' }))).toEqual([0, 2]);
    expect(kept(filter(i, { field: 'id', value: '7' }))).toEqual([0]);
  });
});

describe('slices', () => {
  const big = 'INFO line\n'.repeat(5000);

  it('pauses when the time is up and gives the whole result', async () => {
    let clock = 0;
    let pauses = 0;
    const slicing = { budgetMs: 8, now: () => (clock += 3), yieldToHost: () => (pauses++, Promise.resolve()) };
    const result = await runSliced(buildIndex('log', big), slicing, () => false);
    expect(result?.count).toBe(5000);
    expect(pauses).toBeGreaterThan(10);
  });

  it('stops when it is cancelled', async () => {
    let pauses = 0;
    const slicing = { budgetMs: 0, now: () => 0, yieldToHost: () => (pauses++, Promise.resolve()) };
    expect(await runSliced(buildIndex('log', big), slicing, () => pauses === 2)).toBeUndefined();
    expect(pauses).toBe(2);
  });
});

describe('layout', () => {
  it('has one height but for the opened rows', () => {
    const layout = new RowLayout(20, 10, [[2, 100], [5, 60]]);
    expect([0, 2, 3, 5, 6, 10].map((r) => layout.topOf(r))).toEqual([0, 40, 140, 180, 240, 320]);
    expect([0, 39, 40, 139, 140, 239, 240, 9999, -5].map((y) => layout.rowAt(y))).toEqual([0, 1, 2, 2, 3, 5, 6, 9, 0]);
    expect(new RowLayout(20, 0).rowAt(50)).toBe(0);
  });

  it('never makes a list higher than the browser can place', () => {
    expect(rowLimit(22, 1, 1)).toBe(MAX_ROWS);
    expect(rowLimit(22, 2, 2) * 22 * 4).toBeLessThanOrEqual(30_000_000);
  });
});
