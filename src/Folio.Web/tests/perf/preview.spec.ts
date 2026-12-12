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
    const t0 = Date.now();
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), { docId, displayName: 'big.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false });
    await page.evaluate((d) => window.__folioHost.emit('view.setMode', { docId: d, mode: 'rendered' }), docId);
    await waitRendered(page, seq);
    rows.push({ name: `rendered ${String(Math.round(size / KiB))} KiB`, ms: Date.now() - t0 });
    seq++;
  }

  console.log(`[perf] ${JSON.stringify(rows)}`);
  const twoMiB = rows.find((r) => r.name === 'rendered 2048 KiB');
  expect(twoMiB?.ms).toBeLessThan(15_000);
});
