/**
 * The slicedRender e2e scenario (tests/e2e/slicedRender.spec.ts: 1.5 MiB first render, a task queued from outside and
 * key presses while it renders) with Chromium's CPU throttled 6x (CDP `Emulation.setCPUThrottlingRate`), to reproduce
 * the CI flake folio-kwn (longest task over the e2e's 400 ms limit on a slow runner) on a fast machine and to name what
 * runs in the long tasks.
 *
 * Prints, per run, the longest task (Long Tasks API) and every Long Animation Frame of 150 ms or more with its script
 * entries (invoker, duration, forced style and layout) and its rendering part (style and layout after `renderStart`),
 * so a long task is attributed to script, to the deserialization before the script (the gap between a script's
 * `startTime` and `executionStart`) or to the browser's own rendering. Not part of `test:e2e`: slow (about 40 s a run)
 * and it prints numbers; its one assertion is a generous ceiling (the unsliced task at 6x is several seconds).
 *
 * `FOLIO_THROTTLE` overrides the rate (default 6), `FOLIO_THROTTLE_RUNS` the number of runs (default 3), and
 * `FOLIO_THROTTLE_TRACE=<path prefix>` also writes a CDP trace of each run (Chrome DevTools format, with invalidation
 * tracking) for attribution. Measured findings: docs/PERFORMANCE.md, ADR 0807 addendum (folio-kwn).
 */
import { writeFileSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';
import { openEditorPage, waitRendered } from '../e2e/harness';
import { generateMarkdown } from './perfSupport';

const SIZE = Number(process.env['FOLIO_THROTTLE_KIB'] ?? '1536') * 1024;
const RATE = Number(process.env['FOLIO_THROTTLE'] ?? '6');
const RUNS = Number(process.env['FOLIO_THROTTLE_RUNS'] ?? '3');
/** A path prefix: each run also writes a CDP trace (Chrome DevTools format) there. */
const TRACE = process.env['FOLIO_THROTTLE_TRACE'];
/**
 * Burst mode (folio-3h5), `FOLIO_THROTTLE_BURST=<rate>,<ms>`: the render runs unthrottled except for bursts of `<rate>`x
 * lasting `<ms>`, each after a random gap of 200 to 800 ms, the way a shared CI runner slows the page for a moment rather
 * than for the whole render. `FOLIO_THROTTLE` is ignored then.
 */
const BURST = process.env['FOLIO_THROTTLE_BURST']?.split(',').map(Number);
const LABEL = BURST === undefined ? `${String(RATE)}x` : `bursts ${String(BURST[0])}x/${String(BURST[1])} ms`;

interface ScriptInfo {
  invoker: string;
  type: string;
  fn: string;
  /** The script's file (last path segment) and character position: names the callback when its function is anonymous. */
  source: string;
  start: number;
  /** From the script entry's start to when its code ran: compilation or, for a message, deserialization. */
  before: number;
  duration: number;
  forcedLayout: number;
}

interface FrameInfo {
  start: number;
  duration: number;
  blocking: number;
  /** From `renderStart` to the frame's end: rAF callbacks, style, layout, paint. */
  render: number;
  /** From `styleAndLayoutStart` to the frame's end. */
  styleLayout: number;
  scripts: ScriptInfo[];
}

interface RunResult {
  longestTask: number;
  tasks: { start: number; duration: number }[];
  frames: FrameInfo[];
  longestWait: number;
  inputDelay: number;
  renderMs: number;
}

async function run(page: Page, content: string): Promise<RunResult> {
  await openEditorPage(page);
  const cdp = await page.context().newCDPSession(page);
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), {
    docId: 'big',
    displayName: 'big.md',
    languageId: 'markdown',
    newLineEol: 'lf',
    content,
    version: 1,
    readOnly: false,
  });
  await page.evaluate(() => {
    const w = window as unknown as { __tasks: { start: number; duration: number }[]; __frames: unknown[]; __inputDelay: number };
    w.__tasks = [];
    w.__frames = [];
    w.__inputDelay = 0;
    new PerformanceObserver((list) => {
      for (const e of list.getEntries()) w.__tasks.push({ start: e.startTime, duration: e.duration });
    }).observe({ type: 'longtask', buffered: false });
    new PerformanceObserver((list) => {
      for (const raw of list.getEntries()) {
        const e = raw as PerformanceEntry & {
          blockingDuration: number;
          renderStart: number;
          styleAndLayoutStart: number;
          scripts: (PerformanceEntry & {
            invoker: string;
            invokerType: string;
            sourceFunctionName: string;
            sourceURL: string;
            sourceCharPosition: number;
            executionStart: number;
            forcedStyleAndLayoutDuration: number;
          })[];
        };
        if (e.duration < 150) continue;
        const end = e.startTime + e.duration;
        w.__frames.push({
          start: e.startTime,
          duration: e.duration,
          blocking: e.blockingDuration,
          render: e.renderStart > 0 ? end - e.renderStart : 0,
          styleLayout: e.styleAndLayoutStart > 0 ? end - e.styleAndLayoutStart : 0,
          scripts: e.scripts.map((s) => ({
            invoker: s.invoker,
            type: s.invokerType,
            fn: s.sourceFunctionName,
            source: `${s.sourceURL.split('/').pop() ?? ''}:${String(s.sourceCharPosition)}`,
            start: s.startTime - e.startTime,
            before: s.executionStart - s.startTime,
            duration: s.duration,
            forcedLayout: s.forcedStyleAndLayoutDuration,
          })),
        });
      }
    }).observe({ type: 'long-animation-frame', buffered: false });
    new PerformanceObserver((list) => {
      for (const e of list.getEntries() as PerformanceEventTiming[]) w.__inputDelay = Math.max(w.__inputDelay, e.processingStart - e.startTime);
    }).observe({ type: 'event', durationThreshold: 16, buffered: false } as PerformanceObserverInit);
  });

  const traceEvents: unknown[] = [];
  const tracing = TRACE !== undefined;
  if (tracing) {
    cdp.on('Tracing.dataCollected', (e: { value: unknown[] }) => {
      traceEvents.push(...e.value);
    });
    await cdp.send('Tracing.start', {
      transferMode: 'ReportEvents',
      traceConfig: { includedCategories: ['devtools.timeline', 'disabled-by-default-devtools.timeline', 'disabled-by-default-devtools.timeline.invalidationTracking', 'disabled-by-default-devtools.timeline.stack', 'v8', 'blink', 'toplevel'] },
    });
  }

  const bursting = { on: BURST !== undefined };
  const stillBursting = (): boolean => bursting.on;
  const bursts = (async (): Promise<void> => {
    if (BURST === undefined) return;
    const [rate = 8, ms = 600] = BURST;
    while (stillBursting()) {
      await new Promise((resolve) => setTimeout(resolve, 200 + Math.random() * 600));
      if (!stillBursting()) break;
      await cdp.send('Emulation.setCPUThrottlingRate', { rate });
      await new Promise((resolve) => setTimeout(resolve, ms));
      await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
    }
  })();
  if (BURST === undefined) await cdp.send('Emulation.setCPUThrottlingRate', { rate: RATE });
  const t0 = Date.now();
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'big', mode: 'rendered' }));
  let longestWait = 0;
  for (;;) {
    const before = Date.now();
    const probe = await page.evaluate(() => ({
      state: document.documentElement.dataset['folioRenderState'],
      seq: document.documentElement.dataset['folioRenderSeq'],
      blocks: document.querySelector('#folio-preview .folio-markdown')?.childNodes.length ?? 0,
    }));
    longestWait = Math.max(longestWait, Date.now() - before);
    if (probe.state === 'complete' && probe.seq === '1') break;
    if (probe.blocks > 0) await page.keyboard.press('Shift');
  }

  const renderMs = Date.now() - t0;
  bursting.on = false;
  await bursts;
  await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
  if (tracing) {
    const complete = new Promise((resolve) => cdp.once('Tracing.tracingComplete', resolve));
    await cdp.send('Tracing.end');
    await complete;
    writeFileSync(`${TRACE}-${String(Date.now())}.json`, JSON.stringify({ traceEvents }));
  }
  await waitRendered(page, 1);
  // Let the observers deliver the last frames.
  await page.evaluate(() => new Promise((r) => setTimeout(r, 300)));
  const data = await page.evaluate(() => {
    const w = window as unknown as { __tasks: { start: number; duration: number }[]; __frames: FrameInfo[]; __inputDelay: number };
    return { tasks: w.__tasks, frames: w.__frames, inputDelay: w.__inputDelay };
  });
  await cdp.detach();
  const longestTask = data.tasks.reduce((m, t) => Math.max(m, t.duration), 0);
  return { longestTask, tasks: data.tasks, frames: data.frames, longestWait, inputDelay: data.inputDelay, renderMs };
}

const r = (n: number): string => String(Math.round(n));

test(`sliced first render under ${LABEL} CPU throttling: long tasks attributed`, async ({ browser }) => {
  test.setTimeout(RUNS * 120_000);
  const content = generateMarkdown(SIZE);
  const longest: number[] = [];
  for (let i = 0; i < RUNS; i++) {
    const context = await browser.newContext();
    const page = await context.newPage();
    const result = await run(page, content);
    await context.close();
    longest.push(result.longestTask);
    console.log(
      `[throttled ${LABEL}] run ${String(i + 1)}: longest task ${r(result.longestTask)} ms, longest wait ${r(result.longestWait)} ms, ` +
        `input delay ${r(result.inputDelay)} ms, render ${r(result.renderMs)} ms, tasks >= 50 ms: ${String(result.tasks.length)}, ` +
        `>= 400 ms: ${String(result.tasks.filter((t) => t.duration >= 400).length)}`,
    );
    for (const f of [...result.frames].sort((a, b) => b.duration - a.duration).slice(0, 4)) {
      const scripts = f.scripts
        .map((s) => `${s.type}:${s.invoker}${s.fn === '' ? '' : `/${s.fn}`} (${s.source}) @${r(s.start)} pre ${r(s.before)} run ${r(s.duration)} forced ${r(s.forcedLayout)}`)
        .join('; ');
      const inFrame = result.tasks
        .filter((t) => t.start >= f.start - 1 && t.start < f.start + f.duration)
        .map((t) => `${r(t.duration)}@${r(t.start - f.start)}`)
        .join(', ');
      console.log(`  frame ${r(f.duration)} ms (blocking ${r(f.blocking)}), render ${r(f.render)} (style+layout ${r(f.styleLayout)}), long tasks [${inFrame}]: ${scripts}`);
    }
  }

  const sorted = [...longest].sort((a, b) => a - b);
  console.log(`[throttled ${LABEL}] longest task per run: ${sorted.map(r).join(', ')} ms; median ${r(sorted[Math.floor(sorted.length / 2)] ?? 0)} ms`);
  expect(Math.max(...longest)).toBeLessThan((BURST?.[0] ?? RATE) * 1000);
});
