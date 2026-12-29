/**
 * A first render maps no font file (folio-3h5, ADR 0807 sixth addendum): the idle warm-up (src/render/fontWarmup.ts) has
 * already used every font the preview's text styles need, for Latin and for the other scripts of its sample. Counted in a
 * browser trace, not timed: mapping a font file takes a few milliseconds at most on a development machine, but the first
 * slice of slicedRender.spec.ts, whose bold headings needed four, once took 1109 ms on a CI runner.
 *
 * The browser may drop one set of fallback fonts between the warm-up and the render, and then maps those files again: after a
 * forced garbage collection in 9 of 16 runs, and on a busy CI runner also without one, for a reason not known (CI runs
 * 51103315149 and 52616298280). With four busy processes beside it on GitHub's Windows runners, 46 of 75 renders did so; since
 * the render starts in the task that marks its start, 3 of 75. That comes and goes, while a style or script the warm-up does not
 * show is missing every time. So the render is measured up to three times, each in a renderer process of its own, and one of
 * them has to map nothing at all.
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

interface FontUse {
  /** Families looked up during the render. */
  matched: unknown[];
  /** Font files mapped during the render. */
  mapped: number;
}

/** Opens the editor page in `page`, waits for the warm-up and renders the document; returns the fonts that the render had to get. */
async function fontsOfFirstRender(page: Page): Promise<FontUse> {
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
  await mark('test-editor-drawn');
  // In one task: with a call of its own for each, a busy runner had dropped fonts by the time the render came (see the top).
  await page.evaluate(() => {
    performance.mark('test-render-start');
    void window.__folioHost.emit('view.setMode', { docId: 'd', mode: 'rendered' });
  });
  await waitRendered(page, 1);
  await mark('test-render-end');

  const complete = new Promise<void>((resolve) => {
    cdp.once('Tracing.tracingComplete', () => {
      resolve();
    });
  });
  await cdp.send('Tracing.end');
  await complete;

  const start = events.find((e) => e.name === 'test-render-start');
  const end = events.find((e) => e.name === 'test-render-end');
  if (start === undefined || end === undefined) throw new Error('The trace has no render marks.');
  const main = events.filter((e) => e.pid === start.pid && e.tid === start.tid);
  // The warm-up itself maps fonts and the trace shows it. Without this the zero below could mean only that a browser update
  // renamed the event.
  expect(main.filter((e) => e.name === MAPPED && e.ts < start.ts).length).toBeGreaterThan(3);
  const during = main.filter((e) => e.ts >= start.ts && e.ts <= end.ts);
  return { matched: during.filter((e) => e.name === MATCHED).map((e) => e.args['family_name']), mapped: during.filter((e) => e.name === MAPPED).length };
}

test('a first render maps no font file, whatever weight, slant or script its text has', async ({ browser }) => {
  const attempts: FontUse[] = [];
  do {
    // A new context gets a new renderer process, which has no fonts from the attempt before.
    const context = await browser.newContext();
    attempts.push(await fontsOfFirstRender(await context.newPage()));
    await context.close();
  } while (attempts.length < 3 && attempts.every((a) => a.matched.length + a.mapped > 0));
  expect(attempts, 'every first render had to get fonts').toContainEqual({ matched: [], mapped: 0 });
});
