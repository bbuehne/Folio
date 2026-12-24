/**
 * The CSV/TSV table view in the built editor page (folio-7aq.17, ADR 0250 to 0253), in Edge against the fake
 * host of harness.ts: render-complete in Rendered and Split, quoting, sorting as a view operation, live update,
 * the row cap, the size threshold, theme variables, and source-line scroll sync.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, RenderCompletedPayload, ViewStatePayload } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered } from './harness';
import { DOCUMENT_END } from './keys';

const SAMPLE_CSV = readFileSync(resolve(import.meta.dirname, '../../../../fixtures/data/sample.csv'), 'utf8');
const SAMPLE_TSV = readFileSync(resolve(import.meta.dirname, '../../../../fixtures/data/sample.tsv'), 'utf8');

function payload(content: string, languageId: string, docId = 'd1', version = 1): DocOpenPayload {
  return { docId, displayName: `test.${languageId}`, languageId, newLineEol: 'lf', content, version, readOnly: false };
}

async function open(page: Page, content: string, mode: 'raw' | 'rendered' | 'split', languageId = 'csv', seq = 1): Promise<void> {
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(content, languageId));
  await page.evaluate((m) => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: m }), mode);
  await waitRendered(page, seq);
}

async function completed(page: Page): Promise<RenderCompletedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('render.completed'))) as RenderCompletedPayload[];
}

async function lastViewState(page: Page): Promise<ViewStatePayload['state'] | undefined> {
  return ((await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[]).at(-1)?.state;
}

/** Text of the first cell of every body row currently in the DOM. */
async function firstColumn(page: Page): Promise<string[]> {
  return page.locator('#folio-preview .folio-csv tbody tr td:first-of-type').allTextContents();
}

async function wheel(page: Page, selector: string, events: number, deltaY = 200): Promise<void> {
  const box = await page.locator(selector).boundingBox();
  if (box === null) throw new Error(`${selector} is not laid out`);
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  for (let i = 0; i < events; i++) {
    await page.mouse.wheel(0, deltaY);
    await page.waitForTimeout(16);
  }
}

/** Source line of the first body row that is not hidden behind the sticky header. */
async function tableTopLine(page: Page): Promise<number> {
  return page.evaluate(() => {
    const head = document.querySelector('#folio-preview thead th')?.getBoundingClientRect().bottom ?? 0;
    for (const tr of document.querySelectorAll('#folio-preview tbody tr')) {
      if (tr.getBoundingClientRect().bottom > head + 1) return Number(tr.getAttribute('data-source-start'));
    }

    return -1;
  });
}

/** `rows` records `id,name,score` (score cycles through 0..999); `pad` adds a fourth column of that many characters. */
function numbered(rows: number, pad = 0): string {
  const filler = 'x'.repeat(pad);
  const lines = [pad > 0 ? 'id,name,score,notes' : 'id,name,score'];
  for (let i = 1; i <= rows; i++) lines.push(`${String(i)},Row ${String(i)},${String((i * 7919) % 1000)}${pad > 0 ? `,"${filler}"` : ''}`);
  return lines.join('\n') + '\n';
}

test.describe('CSV table view', () => {
  test('a Rendered CSV page shows the table with exact quoting and reports render.completed', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, SAMPLE_CSV, 'rendered');
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('thead th button')).toHaveText(['id', 'name', 'city', 'score', 'price', 'notes']);
    const body = pane.locator('tbody tr');
    await expect(body).toHaveCount(SAMPLE_CSV.trim().split('\n').length - 1 - 1); // one record spans two lines
    await expect(pane.locator('tbody tr').first().locator('td').nth(1)).toHaveText('Smith, John');
    await expect(pane.locator('tbody tr').first().locator('td').nth(5)).toHaveText('Likes "quotes" and, commas');
    await expect(pane.getByText('multi\nline note')).toHaveCount(1);
    await expect(pane.locator('.folio-csv-summary')).toContainText('delimiter: comma');
    expect(await page.evaluate(() => document.documentElement.dataset['folioRenderState'])).toBe('complete');
    expect(await completed(page)).toEqual([expect.objectContaining({ docId: 'd1', seq: 1, version: 1, blockErrors: 0 })]);
    // The Markdown article is not shown, and nothing was fetched.
    await expect(pane.locator('.folio-markdown')).toBeHidden();
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('a TSV page splits on tabs', async ({ page }) => {
    await openEditorPage(page);
    await open(page, SAMPLE_TSV, 'rendered', 'tsv');
    await expect(page.locator('#folio-preview .folio-csv-summary')).toContainText('delimiter: tab');
    expect(await page.locator('#folio-preview thead th button').count()).toBeGreaterThan(1);
  });

  test('cells are text: HTML in a cell is shown, never parsed', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, 'h,k\n<img src=x onerror="document.title=\'pwned\'">,<script>1</script>\n', 'rendered');
    await expect(page.locator('#folio-preview tbody td').first()).toHaveText('<img src=x onerror="document.title=\'pwned\'">');
    expect(await page.locator('#folio-preview .folio-csv img, #folio-preview .folio-csv script').count()).toBe(0);
    expect(await page.title()).not.toBe('pwned');
    expect(env.blocked).toEqual([]);
  });

  test('one line with very many fields: the table shows the first columns, says so and offers more (ADR 0863)', async ({ page }) => {
    await openEditorPage(page);
    await open(page, `id,name\n1,Ann\n2${',x'.repeat(200_000)}\n3,Bob\n`, 'rendered');
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('.folio-csv-summary')).toContainText('3 rows, 200,001 columns, showing the first 1,000 columns');
    await expect(pane.locator('tbody tr')).toHaveCount(3);
    await expect(pane.locator('tbody td')).toHaveCount(3000);
    await pane.getByRole('button', { name: 'Show 1,000 more columns' }).click();
    await expect(pane.locator('thead th button')).toHaveCount(2000);
    await expect(pane.locator('tbody tr')).toHaveCount(3);
  });

  test('clicking a header sorts ascending, descending, then restores the order; the document is never edited', async ({ page }) => {
    await openEditorPage(page);
    const text = 'n,label\n10,b\n9,a\n100,c\n2,\n';
    await open(page, text, 'rendered');
    const header = page.locator('#folio-preview thead th button').first();
    await expect(page.locator('#folio-preview tbody tr')).toHaveCount(4);

    await header.click();
    await expect.poll(() => firstColumn(page)).toEqual(['2', '9', '10', '100']); // numeric, not text
    await expect(page.locator('#folio-preview thead th').nth(1)).toHaveAttribute('aria-sort', 'ascending');
    await header.click();
    await expect.poll(() => firstColumn(page)).toEqual(['100', '10', '9', '2']);
    await expect(page.locator('#folio-preview thead th').nth(1)).toHaveAttribute('aria-sort', 'descending');
    await header.click();
    await expect.poll(() => firstColumn(page)).toEqual(['10', '9', '100', '2']);
    await expect(page.locator('#folio-preview thead th').nth(1)).toHaveAttribute('aria-sort', 'none');

    // Text column: blanks sort last in both directions.
    const label = page.locator('#folio-preview thead th button').nth(1);
    await label.click();
    await expect.poll(() => firstColumn(page)).toEqual(['9', '10', '100', '2']);
    await label.click();
    await expect.poll(() => firstColumn(page)).toEqual(['100', '10', '9', '2']);

    expect(await page.evaluate(() => window.__folioHost.events('doc.changed'))).toHaveLength(0);
    const reply = await page.evaluate(() => window.__folioHost.request('doc.getText', { docId: 'd1' }));
    expect((reply.payload as { content: string }).content).toBe(text);
    // Every re-render is reported complete.
    expect((await completed(page)).length).toBeGreaterThanOrEqual(6); // the open and five header clicks
    expect(await page.evaluate(() => document.documentElement.dataset['folioRenderState'])).toBe('complete');
  });

  test('the first-row-is-header toggle switches between header names and A, B, C', async ({ page }) => {
    await openEditorPage(page);
    await open(page, 'x,y\n1,2\n', 'rendered');
    await expect(page.locator('#folio-preview thead th button')).toHaveText(['x', 'y']);
    await page.locator('#folio-preview [data-folio-csv-header-toggle]').uncheck();
    await expect(page.locator('#folio-preview thead th button')).toHaveText(['A', 'B']);
    await expect(page.locator('#folio-preview tbody tr')).toHaveCount(2);
    await page.locator('#folio-preview [data-folio-csv-header-toggle]').check();
    await expect(page.locator('#folio-preview tbody tr')).toHaveCount(1);
  });

  test('typing in Split mode updates the table live: pending while it lags, complete after, same seq', async ({ page }) => {
    await openEditorPage(page);
    await open(page, 'a,b\n1,2\n', 'split');
    await page.locator('#folio-editor').click({ position: { x: 120, y: 40 } });
    await page.keyboard.press(DOCUMENT_END);
    await page.keyboard.type('3,4');
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview tbody tr')).toHaveCount(2);
    await expect(page.locator('#folio-preview tbody tr').nth(1).locator('td')).toHaveText(['3', '4']);
    const done = await completed(page);
    expect(done.at(-1)).toEqual(expect.objectContaining({ seq: 1, version: 4 }));
    expect(await page.evaluate(() => document.documentElement.dataset['folioRenderSeq'])).toBe('1');
  });

  test('a 60,000-row file renders only the first rows with a notice, and shows more on request', async ({ page }) => {
    await openEditorPage(page);
    const text = numbered(60_000, 60); // about 4.7 MB: just under the 5 MiB preview threshold
    expect(text.length).toBeLessThan(5 * 1024 * 1024);
    const t0 = Date.now();
    await open(page, text, 'rendered');
    const ms = Date.now() - t0;
    const pane = page.locator('#folio-preview');
    await expect(pane.locator('tbody tr')).toHaveCount(2000);
    await expect(pane.locator('.folio-csv-more')).toContainText('Showing the first 2,000 of 60,000 rows.');
    await expect(pane.locator('.folio-csv-summary')).toContainText('60,000 rows');
    const done = (await completed(page)).at(-1);
    console.log(`[csv] ${String(Math.round(text.length / 1024))} KB, 60,000 rows: open to render-complete ${String(ms)} ms (host chunking included), render.completed durationMs=${String(done?.durationMs)}`);

    // The page stays responsive: a sort over all rows returns the top of the sorted whole.
    await pane.locator('thead th button').nth(2).click();
    await expect(pane.locator('thead th').nth(3)).toHaveAttribute('aria-sort', 'ascending');
    await expect.poll(async () => Number(await pane.locator('tbody tr td:nth-of-type(3)').first().textContent())).toBe(0);
    const sorted = await pane.locator('tbody tr td:nth-of-type(3)').allTextContents();
    expect(sorted).toHaveLength(2000);
    expect(Number(sorted[1999])).toBeLessThanOrEqual(34); // 60,000 rows over 1,000 distinct scores: 60 each, so 2,000 rows reach score 33

    await pane.locator('.folio-csv-more button').click();
    await expect(pane.locator('tbody tr')).toHaveCount(4000);
  });

  test('above the size threshold the preview is off with a notice, and complete', async ({ page }) => {
    await openEditorPage(page, { hello: { ...DEFAULT_HELLO, settings: { ...DEFAULT_HELLO.settings, previewThresholdBytes: 65536 } } });
    await open(page, numbered(8000), 'rendered');
    const notice = page.locator('#folio-preview .folio-preview-notice');
    await expect(notice).toBeVisible();
    await expect(notice).toContainText('Live preview is off');
    await expect(page.locator('#folio-preview tbody tr')).toHaveCount(0);
    await expect(page.locator('#folio-preview .folio-csv')).toBeHidden();
    expect(await page.evaluate(() => document.documentElement.dataset['folioRenderState'])).toBe('complete');
  });

  test('uses the preview theme variables in light and dark', async ({ page }) => {
    await openEditorPage(page);
    await open(page, 'a,b\n1,2\n', 'rendered');
    const colors = async (): Promise<{ fg: string; head: string }> =>
      page.evaluate(() => ({
        fg: getComputedStyle(document.querySelector('#folio-preview tbody td') as Element).color,
        head: getComputedStyle(document.querySelector('#folio-preview thead th') as Element).backgroundColor,
      }));
    const light = await colors();
    await page.evaluate((m) => window.__folioHost.emit('theme.changed', m), { mode: 'dark', accent: '#0078d4', reducedMotion: true });
    await expect.poll(async () => (await colors()).fg).not.toBe(light.fg);
    const dark = await colors();
    expect(dark.head).not.toBe(light.head);
  });

  test('scroll sync: the editor drives the table by source line and the table drives the editor; sorting turns sync off', async ({ page }) => {
    await openEditorPage(page);
    await open(page, numbered(1500), 'split');

    await wheel(page, '#folio-editor', 40);
    await expect.poll(async () => (await lastViewState(page))?.firstVisibleLine ?? 1, { timeout: 5000 }).toBeGreaterThan(100);
    await page.waitForTimeout(400);
    const editorLine = (await lastViewState(page))?.firstVisibleLine ?? 0;
    const tableLine = await tableTopLine(page);
    console.log(`[csv sync] editor top line ${String(editorLine)} -> table top row line ${String(tableLine)}`);
    // Read again until both sides are there: a slow machine is still scrolling after the wait above.
    await expect.poll(async () => Math.abs((await tableTopLine(page)) - ((await lastViewState(page))?.firstVisibleLine ?? 1e6))).toBeLessThanOrEqual(3);

    await wheel(page, '#folio-preview', 20, 300);
    await page.waitForTimeout(500);
    const tableLine2 = await tableTopLine(page);
    await expect.poll(async () => (await lastViewState(page))?.firstVisibleLine ?? 0, { timeout: 5000 }).toBeGreaterThan(editorLine + 20);
    const editorLine3 = (await lastViewState(page))?.firstVisibleLine ?? 0;
    console.log(`[csv sync] table top row line ${String(tableLine2)} -> editor top line ${String(editorLine3)}`);
    // Read again until both sides are there: a slow machine is still scrolling after the wait above.
    await expect.poll(async () => Math.abs((await tableTopLine(page)) - ((await lastViewState(page))?.firstVisibleLine ?? 1e6))).toBeLessThanOrEqual(3);

    // Sorted rows are not in source order: scrolling the table no longer moves the editor.
    await page.locator('#folio-preview thead th button').nth(2).click();
    await expect(page.locator('#folio-preview thead th').nth(3)).toHaveAttribute('aria-sort', 'ascending');
    await page.waitForTimeout(300);
    const before = (await lastViewState(page))?.scrollTop;
    await wheel(page, '#folio-preview', 10, 300);
    await page.waitForTimeout(500);
    expect((await lastViewState(page))?.scrollTop).toBe(before);
  });
});
