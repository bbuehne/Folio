/**
 * A first render maps no font file (folio-3h5, ADR 0807 sixth addendum): the idle warm-up (src/render/fontWarmup.ts) has
 * already used every font the preview's text styles need, for Latin and for the other scripts of its sample. Counted in a
 * browser trace, not timed: mapping a font file takes a few milliseconds at most on a development machine, but the first
 * slice of slicedRender.spec.ts, whose bold headings needed four, once took 1109 ms on a CI runner.
 *
 * The browser may drop a set of fallback fonts between the warm-up and the render, and then maps those files again: after a
 * garbage collection, and on a busy CI runner most of the time without one (CI runs 51103315149 and 52616298280). That is the
 * browser's doing, so more attempts do not rule it out. Instead the page lays out one line of body text in the task that starts
 * the render: it has the browser keep that set, or get it back. The line may get only fonts that the warm-up had, known by
 * family and file size, and the render must get none at all.
 */
import { expect, test, type Page } from '@playwright/test';
import { FONT_WARMUP_MEASURE, FONT_WARMUP_PARTS } from '../../src/render/fontWarmup';
import { openEditorPage, waitRendered } from './harness';

const WORDS = 'watcher café 📄 مرحبا 日本語';

const DOCUMENT = [
  ...[1, 2, 3, 4, 5, 6].map((level) => `${'#'.repeat(level)} ${WORDS} and *${WORDS}* and \`${WORDS}\``),
  `${WORDS} **${WORDS}** *${WORDS}* ***${WORDS}*** \`${WORDS}\` [${WORDS}](https://example.com/1)`,
  `- ${WORDS}\n- [ ] ${WORDS}`,
  `> ${WORDS}`,
  `| ${WORDS} | b |\n| --- | --- |\n| ${WORDS} | 2 |`,
  `\`\`\`js\n// ${WORDS}\nconst text = '${WORDS}';\n\`\`\``,
].join('\n\n');

interface TraceEvent {
  name: string;
  ts: number;
  pid: number;
  tid: number;
  args: Record<string, unknown>;
}

/** Chromium's trace events for a font looked up by family and style, and for a font file mapped to make a typeface. */
const MATCHED = 'FontDataManager::onMatchFamilyStyle';
const MAPPED = 'FontDataManager - using mapped file';
/** Follows MAPPED, with the size of the file. */
const MADE = 'FontDataManager::onMakeFromStreamArgs';

/** The fonts that these events got, in order: the family, and the size of its file if there is one ("Consolas 453088"). */
function fontsIn(events: readonly TraceEvent[]): string[] {
  const fonts: string[] = [];
  for (const e of events) {
    if (e.name === MATCHED) fonts.push(String(e.args['family_name']));
    else if (e.name === MADE) fonts.push(`${fonts.pop() ?? 'no family'} ${String(e.args['size'])}`);
  }
  return fonts;
}

interface FontUse {
  /** Fonts that the page got until then, which includes the warm-up. */
  before: string[];
  /** Fonts that the line of body text got. */
  line: string[];
  /** Fonts that the render got. */
  render: string[];
}

/** Opens the editor page in `page`, waits for the warm-up, collects garbage if asked to, and renders the document. */
async function fontsOfFirstRender(page: Page, collectGarbage: boolean): Promise<FontUse> {
  const cdp = await page.context().newCDPSession(page);
  const events: TraceEvent[] = [];
  cdp.on('Tracing.dataCollected', (e) => {
    events.push(...(e.value as unknown as TraceEvent[]));
  });
  await cdp.send('Tracing.start', { transferMode: 'ReportEvents', traceConfig: { includedCategories: ['fonts', 'blink.user_timing'] } });

  await openEditorPage(page);
  await page.waitForFunction(([name, parts]) => performance.getEntriesByName(name).length === parts, [FONT_WARMUP_MEASURE, FONT_WARMUP_PARTS] as const);
  await page.evaluate(
    (content) => window.__folioHost.request('doc.open', { docId: 'd', displayName: 'd.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false }),
    DOCUMENT,
  );
  // Two frames, so the editor has drawn the text (its own fonts are not the preview's); two after the render, so its last
  // blocks were laid out.
  const mark = (name: string): Promise<void> =>
    page.evaluate(
      (n) =>
        new Promise<void>((resolve) => {
          requestAnimationFrame(() => {
            requestAnimationFrame(() => {
              performance.mark(n);
              resolve();
            });
          });
        }),
      name,
    );
  if (collectGarbage) {
    await cdp.send('HeapProfiler.collectGarbage');
    await mark('test-collected');
  }
  await page.evaluate((words) => {
    // See the top.
    performance.mark('test-line-start');
    const host = document.createElement('div');
    host.style.cssText = 'position:fixed;left:-10000px;top:0;width:640px;visibility:hidden';
    const text = host.appendChild(document.createElement('article'));
    text.className = 'folio-markdown';
    text.appendChild(document.createElement('p')).textContent = words;
    document.body.appendChild(host);
    host.getBoundingClientRect();
    host.remove();
    performance.mark('test-render-start');
    void window.__folioHost.emit('view.setMode', { docId: 'd', mode: 'rendered' });
  }, WORDS);
  await waitRendered(page, 1);
  await mark('test-render-end');

  const complete = new Promise<void>((resolve) => {
    cdp.once('Tracing.tracingComplete', () => {
      resolve();
    });
  });
  await cdp.send('Tracing.end');
  await complete;

  const line = events.find((e) => e.name === 'test-line-start');
  const start = events.find((e) => e.name === 'test-render-start');
  const end = events.find((e) => e.name === 'test-render-end');
  if (line === undefined || start === undefined || end === undefined) throw new Error('The trace has no render marks.');
  const main = events.filter((e) => e.pid === start.pid && e.tid === start.tid).sort((a, b) => a.ts - b.ts);
  const between = (from: number, to: number): TraceEvent[] => main.filter((e) => e.ts >= from && e.ts < to);
  const parts = [between(0, line.ts), between(line.ts, start.ts), between(start.ts, end.ts)] as const;
  // The warm-up itself maps fonts and the trace shows it. Without this, no font during the render could mean only that a
  // browser update renamed the events.
  expect(parts[0].filter((e) => e.name === MAPPED).length).toBeGreaterThan(3);
  // Every mapped file has a size, or a font could go by without a name.
  for (const part of parts) expect(part.filter((e) => e.name === MADE).length).toBe(part.filter((e) => e.name === MAPPED).length);
  return { before: fontsIn(parts[0]), line: fontsIn(parts[1]), render: fontsIn(parts[2]) };
}

for (const collectGarbage of [false, true]) {
  test(`a first render maps no font file, whatever weight, slant or script its text has${collectGarbage ? ', after a garbage collection' : ''}`, async ({ page }) => {
    const { before, line, render } = await fontsOfFirstRender(page, collectGarbage);
    expect(line.filter((font) => !before.includes(font)), 'fonts of body text that the warm-up never had').toEqual([]);
    expect(render, 'fonts that the render had to get').toEqual([]);
  });
}
