/**
 * Time-sliced first render of a large Markdown document (folio-8gx.8, ADR 0807), in Edge against the fake host.
 *
 * Before folio-8gx.8 the first patch of a 1.5 MiB document was one main-thread task of about a second: the page took
 * no input and could not scroll until it ended. Now the patch yields between slices, so the page answers within the
 * frame it is laying out. This spec measures that (Long Tasks API, and how long a queued task waits, both by the page's own clock),
 * checks that the top of the document shows while the page is still pending, and that the result is the DOM the other,
 * non-progressive patch path builds for the same document. That the sliced DOM equals an unsliced patch exactly is
 * asserted in Vitest (patch.test.ts, preview.test.ts), where both run side by side.
 *
 * The limits are several times the measured values (docs/PERFORMANCE.md) and far below the unsliced task.
 */
import { expect, test, type Page } from '@playwright/test';
import { generateMarkdown } from '../perf/perfSupport';
import { openEditorPage, waitRendered } from './harness';

const SIZE = 1536 * 1024;

function payload(content: string, docId: string, version = 1): Record<string, unknown> {
  return { docId, displayName: 'big.md', languageId: 'markdown', newLineEol: 'lf', content, version, readOnly: false };
}

interface Article {
  html: string;
  blocks: number;
  starts: number[];
}

async function article(page: Page): Promise<Article> {
  return page.evaluate(() => {
    const el = document.querySelector('#folio-preview .folio-markdown');
    if (el === null) throw new Error('no preview article');
    const starts = [...el.children].map((c) => Number(c.getAttribute('data-source-start'))).filter((n) => Number.isFinite(n) && n > 0);
    return { html: el.innerHTML, blocks: el.childNodes.length, starts };
  });
}

test('a large first render keeps the page responsive, shows the top first and ends complete', async ({ page }) => {
  test.setTimeout(120_000);
  await openEditorPage(page);
  const content = generateMarkdown(SIZE);
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(content, 'big'));
  await page.evaluate(() => {
    const w = window as unknown as { __longest: number; __inputDelay: number; __inputs: number; __frames: string[]; __t0: number; __longestAt: number };
    w.__longest = 0;
    w.__longestAt = 0;
    w.__t0 = performance.now();
    w.__frames = [];
    w.__inputDelay = 0;
    w.__inputs = 0;
    new PerformanceObserver((list) => {
      for (const e of list.getEntries()) {
        if (e.duration <= w.__longest) continue;
        w.__longest = e.duration;
        w.__longestAt = e.startTime - w.__t0;
      }
    }).observe({ type: 'longtask', buffered: false });
    // Diagnostics only (folio-3h5): what a long frame ran, so a CI failure names its cause (a script, the deserialization
    // before a script's code, or the browser's own style and layout). Not asserted. Each frame is placed in time from the
    // mode switch that starts the render (`@`); each script is named by its function and its file and character position
    // (an anonymous callback in the bundle has no name).
    new PerformanceObserver((list) => {
      for (const raw of list.getEntries()) {
        const e = raw as PerformanceEntry & {
          styleAndLayoutStart: number;
          scripts: (PerformanceEntry & {
            invoker: string;
            executionStart: number;
            forcedStyleAndLayoutDuration: number;
            sourceFunctionName: string;
            sourceURL: string;
            sourceCharPosition: number;
          })[];
        };
        if (e.duration < 150) continue;
        const r = (n: number): string => String(Math.round(n));
        const scripts = e.scripts.map(
          (x) =>
            `${x.invoker} [${x.sourceFunctionName === '' ? '?' : x.sourceFunctionName} ${x.sourceURL.split('/').pop() ?? ''}:${String(x.sourceCharPosition)}] ` +
            `pre ${r(x.executionStart - x.startTime)} run ${r(x.duration)} forced ${r(x.forcedStyleAndLayoutDuration)}`,
        );
        const styleLayout = e.styleAndLayoutStart > 0 ? e.startTime + e.duration - e.styleAndLayoutStart : 0;
        w.__frames.push(`@${r(e.startTime - w.__t0)} ${r(e.duration)} ms (style+layout ${r(styleLayout)}): ${scripts.length === 0 ? 'no script' : scripts.join('; ')}`);
      }
    }).observe({ type: 'long-animation-frame', buffered: false });
    // Event Timing: only events of 16 ms or more are reported; none means every key was handled within a frame.
    new PerformanceObserver((list) => {
      for (const e of list.getEntries() as PerformanceEventTiming[]) w.__inputDelay = Math.max(w.__inputDelay, e.processingStart - e.startTime);
    }).observe({ type: 'event', durationThreshold: 16, buffered: false } as PerformanceObserverInit);
    document.addEventListener('keydown', () => w.__inputs++, true);
    // How long a queued task waits for the main thread: a message to the page itself, sent again 5 ms after each arrival.
    // Measured in the page, because a round trip from the test also counts pauses of the test process and of the machine
    // (folio-3h5: 647 ms on CI while the page's longest task was 70 ms).
    const waits = window as unknown as { __longestWait: number; __pings: number };
    waits.__longestWait = 0;
    waits.__pings = 0;
    const channel = new MessageChannel();
    let sent = performance.now();
    channel.port1.onmessage = () => {
      waits.__longestWait = Math.max(waits.__longestWait, performance.now() - sent);
      waits.__pings++;
      setTimeout(() => {
        sent = performance.now();
        channel.port2.postMessage(0);
      }, 5);
    };
    channel.port2.postMessage(0);
  });
  await page.evaluate(() => {
    (window as unknown as { __t0: number }).__t0 = performance.now();
    return window.__folioHost.emit('view.setMode', { docId: 'big', mode: 'rendered' });
  });

  // While it renders: is the top of the document shown before the page reports complete? The round trip is for the log only.
  let longestRoundTrip = 0;
  let partial: { blocks: number; state: string | undefined } | undefined;
  for (;;) {
    const t0 = Date.now();
    const probe = await page.evaluate(() => ({
      state: document.documentElement.dataset['folioRenderState'],
      seq: document.documentElement.dataset['folioRenderSeq'],
      blocks: document.querySelector('#folio-preview .folio-markdown')?.childNodes.length ?? 0,
    }));
    longestRoundTrip = Math.max(longestRoundTrip, Date.now() - t0);
    if (probe.state === 'complete' && probe.seq === '1') break;
    if (partial === undefined && probe.blocks > 0) partial = { blocks: probe.blocks, state: probe.state };
    if (probe.blocks > 0) await page.keyboard.press('Shift'); // real input while the blocks go in
  }

  await waitRendered(page, 1);
  const timing = await page.evaluate(() => {
    const w = window as unknown as { __longest: number; __longestAt: number; __inputDelay: number; __inputs: number; __frames: string[] };
    const w0 = (window as unknown as { __t0: number }).__t0;
    // When the preview's font warm-up ran (fontWarmup.ts), from the mode switch, and how long it took: diagnostics only.
    const warmup = performance.getEntriesByName('folio-font-warmup').map((m) => `@${String(Math.round(m.startTime - w0))} ${String(Math.round(m.duration))} ms`);
    const { __longestWait: longestWait, __pings: pings } = window as unknown as { __longestWait: number; __pings: number };
    return { longestWait, pings, longestTask: w.__longest, longestAt: w.__longestAt, inputDelay: w.__inputDelay, inputs: w.__inputs, frames: w.__frames, warmup };
  });
  const sliced = await article(page);
  console.log(
    `[sliced] ${String(SIZE / 1024)} KiB: longest task ${String(Math.round(timing.longestTask))} ms @${String(Math.round(timing.longestAt))}, longest wait for a queued task ${String(Math.round(timing.longestWait))} ms (${String(timing.pings)} sent), longest round trip from the test ${String(longestRoundTrip)} ms, ` +
      `${String(timing.inputs)} keys, longest input delay ${String(Math.round(timing.inputDelay))} ms, first shown ${String(partial?.blocks)} of ${String(sliced.blocks)} nodes, font warm-up ${timing.warmup.length === 0 ? 'not run' : timing.warmup.join(', ')}` +
      (timing.frames.length === 0 ? '' : `; frames of 150 ms or more: ${timing.frames.join(' | ')}`),
  );

  expect(partial?.state).toBe('pending');
  expect(partial?.blocks ?? 0).toBeLessThan(sliced.blocks);
  expect(timing.longestTask).toBeLessThan(400); // unsliced: about 1,000 ms for this document
  expect(timing.pings).toBeGreaterThan(20);
  expect(timing.longestWait).toBeLessThan(600);
  expect(timing.inputs).toBeGreaterThan(0);
  expect(timing.inputDelay).toBeLessThan(400);

  // Every block, in source order: no batch lost, repeated or reordered.
  expect(sliced.starts.length).toBeGreaterThan(1000);
  for (let i = 1; i < sliced.starts.length; i++) expect(sliced.starts[i]).toBeGreaterThan(sliced.starts[i - 1] ?? 0);
  expect(await page.evaluate(() => window.__folioHost.events('render.completed').length)).toBe(1);

  // The same document reached through the other patch path (a non-empty preview: every block built off the page, then
  // inserted at once) gives the same DOM.
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload('Short.\n', 'other'));
  await waitRendered(page, 2);
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(content, 'other', 2));
  await waitRendered(page, 3);
  const other = await article(page);
  expect(other.blocks).toBe(sliced.blocks);
  expect(other.html === sliced.html).toBe(true); // not toBe on 5 MB strings: the diff would be unreadable
});
