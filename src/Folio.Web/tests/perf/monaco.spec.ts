/**
 * Monaco with a 50 MB document (folio-3ep): open, typing latency and scrolling in the raw editor, in Edge (the
 * WebView2 engine) against the fake host. Typing latency comes from the Event Timing API (input delay + handlers +
 * until the next paint, the INP measure); entries under 16 ms are not reported by the browser, so "none over 16 ms"
 * means every keystroke painted within a frame. Scrolling is measured as gaps between animation frames while the
 * wheel scrolls. Limits are an order of magnitude above the measurements: they catch a regression, not jitter.
 */
import { expect, test, type Page } from '@playwright/test';
import { openEditorPage, waitRendered } from '../e2e/harness';
import { generateDocument, percentile } from './perfSupport';

const MiB = 1024 * 1024;

interface Observed {
  events: { name: string; duration: number }[];
  frames: number[];
}

async function startObserving(page: Page): Promise<void> {
  await page.evaluate(() => {
    const w = window as unknown as { __perf: Observed; __perfRaf?: number };
    w.__perf = { events: [], frames: [] };
    new PerformanceObserver((list) => {
      for (const e of list.getEntries()) w.__perf.events.push({ name: e.name, duration: e.duration });
    }).observe({ type: 'event', durationThreshold: 16, buffered: false } as PerformanceObserverInit);
    let last = performance.now();
    const tick = (t: number): void => {
      w.__perf.frames.push(t - last);
      last = t;
      w.__perfRaf = requestAnimationFrame(tick);
    };
    w.__perfRaf = requestAnimationFrame(tick);
  });
}

async function stopObserving(page: Page): Promise<Observed> {
  return page.evaluate(() => {
    const w = window as unknown as { __perf: Observed; __perfRaf?: number };
    if (w.__perfRaf !== undefined) cancelAnimationFrame(w.__perfRaf);
    return w.__perf;
  });
}

for (const [label, size, kind] of [
  ['5 MB Markdown', 5 * MiB, 'markdown'],
  ['50 MB Markdown', 50 * MiB, 'markdown'],
  ['50 MB CSV', 50 * MiB, 'csv'],
] as const) {
  test(`raw editor with ${label}: open, typing, scrolling`, async ({ page }) => {
    const content = generateDocument(size, kind);
    await openEditorPage(page);
    const t0 = Date.now();
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), {
      docId: 'd1', displayName: kind === 'csv' ? 'big.csv' : 'big.md', languageId: kind === 'csv' ? 'csv' : 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false,
    });
    await waitRendered(page, 1);
    const openMs = Date.now() - t0;

    // Typing in the middle of the document.
    await page.locator('#folio-editor').click({ position: { x: 200, y: 60 } });
    await page.keyboard.press('Control+End');
    await page.keyboard.press('Control+Home');
    for (let i = 0; i < 40; i++) await page.keyboard.press('PageDown');
    await startObserving(page);
    const k0 = Date.now();
    const typed = 'The quick brown fox jumps over the lazy dog. ';
    await page.keyboard.type(typed, { delay: 30 });
    for (let i = 0; i < 10; i++) await page.keyboard.press('Enter', { delay: 30 });
    for (let i = 0; i < 10; i++) await page.keyboard.press('Backspace', { delay: 30 });
    const typingWallMs = Date.now() - k0;
    const typing = await stopObserving(page);

    // Scrolling with the wheel, then a jump to the end and back.
    await startObserving(page);
    const box = await page.locator('#folio-editor').boundingBox();
    if (box === null) throw new Error('no editor box');
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
    for (let i = 0; i < 60; i++) {
      await page.mouse.wheel(0, 600);
      await page.evaluate(() => new Promise((r) => { requestAnimationFrame(() => { r(null); }); }));
    }
    const j0 = Date.now();
    await page.keyboard.press('Control+End');
    await page.evaluate(() => new Promise((r) => { requestAnimationFrame(() => { requestAnimationFrame(() => { r(null); }); }); }));
    await page.keyboard.press('Control+Home');
    await page.evaluate(() => new Promise((r) => { requestAnimationFrame(() => { requestAnimationFrame(() => { r(null); }); }); }));
    const jumpMs = Date.now() - j0;
    const scroll = await stopObserving(page);

    const keyEvents = typing.events.filter((e) => e.name.startsWith('key') || e.name === 'beforeinput' || e.name === 'input');
    const result = {
      label,
      chars: content.length,
      openMs,
      keystrokes: typed.length + 20,
      typingWallMs,
      keyEventsOver16ms: keyEvents.length,
      keyEventMaxMs: keyEvents.length === 0 ? 0 : Math.max(...keyEvents.map((e) => e.duration)),
      typingFrameP95Ms: Math.round(percentile(typing.frames, 95)),
      typingFrameMaxMs: Math.round(Math.max(...typing.frames)),
      scrollFrames: scroll.frames.length,
      scrollFrameP95Ms: Math.round(percentile(scroll.frames, 95)),
      scrollFrameMaxMs: Math.round(Math.max(...scroll.frames)),
      jumpEndAndBackMs: jumpMs,
    };
    console.log(`[perf] ${JSON.stringify(result)}`);
    const changes = await page.evaluate(() => window.__folioHost.events('doc.changed').length);
    expect(changes).toBeGreaterThan(0);
    expect(result.keyEventMaxMs).toBeLessThan(500);
    expect(result.scrollFrameMaxMs).toBeLessThan(1000);
    expect(openMs).toBeLessThan(60_000);
  });
}
