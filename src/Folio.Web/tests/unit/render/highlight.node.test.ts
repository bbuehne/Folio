// @vitest-environment node
// The per-line time limit of code highlighting (folio-0rg, ADR 0264), with a clock the test moves.
import { afterEach, expect, it, vi } from 'vitest';
import { CodeHighlighter, HIGHLIGHT_LINE_LIMIT_MS } from '../../../src/render/highlight';

const LINE = 'const x = 1;';

afterEach(() => {
  vi.restoreAllMocks();
});

/** The number of token spans of {@link LINE} when the tokenizer's first look at the clock after its start says that `waitedMs` passed. */
async function tokensAfterWaiting(waitedMs: number): Promise<number> {
  const highlighter = new CodeHighlighter();
  await highlighter.prepare(['typescript']);
  let calls = 0;
  vi.spyOn(Date, 'now').mockImplementation(() => (calls++ === 0 ? 0 : waitedMs));
  const { code, grammar } = highlighter.render(LINE, 'ts', 'typescript');
  vi.restoreAllMocks();
  expect(grammar).toBe('typescript');
  expect(calls).toBeGreaterThan(1);
  return JSON.stringify(code).split('"--sl:').length - 1;
}

it('a line keeps all its colours when the worker had to wait for the processor', async () => {
  const undisturbed = await tokensAfterWaiting(0);
  expect(undisturbed).toBeGreaterThan(3);
  expect(await tokensAfterWaiting(HIGHLIGHT_LINE_LIMIT_MS - 1)).toBe(undisturbed);
});

it('a line past the limit is still cut short, so one bad line cannot use up the time of the whole render', async () => {
  expect(await tokensAfterWaiting(HIGHLIGHT_LINE_LIMIT_MS + 1)).toBeLessThan(await tokensAfterWaiting(0));
});
