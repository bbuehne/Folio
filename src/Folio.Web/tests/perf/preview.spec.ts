/**
 * Rendered-view open time by Markdown size (folio-8gx.1, ADR 0802), in Edge against the fake host. Before the inert
 * document rotation in patch.ts a first render was quadratic in blocks (2 MiB: 24 s); the limit catches that coming
 * back with a wide margin, not jitter.
 */
import { expect, test } from '@playwright/test';
import { openEditorPage, waitRendered } from '../e2e/harness';
import { generateMarkdown, type Timed } from './perfSupport';

const KiB = 1024;

test('rendered view open time by document size', async ({ page }) => {
  await openEditorPage(page);
  const rows: Timed[] = [];
  let seq = 1;
  for (const size of [256 * KiB, 1024 * KiB, 2048 * KiB, 5_000_000]) {
    const content = generateMarkdown(size);
    const docId = `d${String(seq)}`;
    await page.evaluate(() => {
      const w = window as unknown as { __longest: number };
      w.__longest = 0;
      new PerformanceObserver((list) => {
        for (const e of list.getEntries()) w.__longest = Math.max(w.__longest, e.duration);
      }).observe({ type: 'longtask', buffered: false });
    });
    const t0 = Date.now();
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), { docId, displayName: 'big.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false });
    await page.evaluate((d) => window.__folioHost.emit('view.setMode', { docId: d, mode: 'rendered' }), docId);
    await waitRendered(page, seq);
    const ms = Date.now() - t0;
    const longest = await page.evaluate(() => (window as unknown as { __longest: number }).__longest);
    rows.push({ name: `rendered ${String(Math.round(size / KiB))} KiB (longest main-thread task ${String(Math.round(longest))} ms)`, ms });
    seq++;
  }

  console.log(`[perf] ${JSON.stringify(rows)}`);
  const twoMiB = rows.find((r) => r.name.startsWith('rendered 2048 KiB'));
  expect(twoMiB?.ms).toBeLessThan(15_000);
});

test('split view: keystroke to updated preview by document size', async ({ page }) => {
  await openEditorPage(page);
  const rows: Timed[] = [];
  let seq = 1;
  for (const size of [100 * KiB, 1024 * KiB, 2048 * KiB]) {
    const content = generateMarkdown(size);
    const docId = `s${String(seq)}`;
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), { docId, displayName: 'big.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false });
    await page.evaluate((d) => window.__folioHost.emit('view.setMode', { docId: d, mode: 'split' }), docId);
    await waitRendered(page, seq);
    await page.locator('#folio-editor').click({ position: { x: 120, y: 40 } });
    await page.keyboard.press('Control+Home');
    await page.keyboard.press('End');
    const samples: number[] = [];
    for (let i = 0; i < 3; i++) {
      const before = await page.evaluate(() => window.__folioHost.events('render.completed').length);
      const t0 = Date.now();
      await page.keyboard.press('KeyX');
      await page.waitForFunction((n) => window.__folioHost.events('render.completed').length > n, before, { timeout: 120_000 });
      samples.push(Date.now() - t0);
    }

    rows.push({ name: `split ${String(Math.round(size / KiB))} KiB keystroke -> preview (median of 3)`, ms: [...samples].sort((a, b) => a - b)[1] ?? Number.NaN });
    seq++;
  }

  console.log(`[perf] ${JSON.stringify(rows)}`);
  expect(rows).toHaveLength(3);
});
