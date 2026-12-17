/**
 * Changed-row highlight in the CSV/TSV table view after an automatic reload (folio-2ep, ADR 0370, builds on ADR 0352 to 0359):
 * the fake host sends `doc.applyEdits { reason: 'reload', highlight: true }` and the table marks the rows whose source lines
 * changed, by source line (so a view-only sort cannot mark the wrong row), keeps its scroll position and clears the mark.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, HelloResult, TextEdit } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered } from './harness';

/** Header on line 1; the record `rN` is on line N + 1. */
function csv(rows: number): string {
  return ['id,name', ...Array.from({ length: rows }, (_, i) => `r${String(i + 1)},name ${String(i + 1)}`)].join('\n') + '\n';
}

const rowLine = (n: number): number => n + 1;

async function request(page: Page, type: string, payload: unknown): Promise<{ payload?: unknown; error?: { code: string; message: string } }> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

async function open(page: Page, content: string): Promise<void> {
  const payload: DocOpenPayload = { docId: 'd1', displayName: 'data.csv', languageId: 'csv', newLineEol: 'lf', content, version: 1, readOnly: false };
  await request(page, 'doc.open', payload);
  await waitRendered(page, 1);
  await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
  await expect(page.locator('#folio-preview .folio-csv tbody tr').first()).toBeAttached();
}

async function reload(page: Page, edits: TextEdit[], highlight = true): Promise<void> {
  const current = ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;
  const reply = await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: current, edits, reason: 'reload', highlight, keepScroll: true });
  expect(reply.error).toBeUndefined();
}

const replaceLine = (line: number, oldLength: number, text: string): TextEdit => ({ range: { startLine: line, startColumn: 1, endLine: line, endColumn: oldLength + 1 }, text });
const rowText = (n: number): string => `r${String(n)},name ${String(n)}`;

/** First-cell texts of the marked body rows, and whether the header row is marked. */
async function marked(page: Page): Promise<string[]> {
  return page.locator('#folio-preview .folio-csv tbody tr[data-folio-changed]').evaluateAll((trs) => trs.map((tr) => tr.querySelector('td')?.textContent ?? ''));
}

const headerMarked = (page: Page): Promise<boolean> => page.locator('#folio-preview .folio-csv thead tr[data-folio-changed]').count().then((n) => n > 0);

/** These specs test the 1.8 s flash itself (ADR 0353), which is the `fade` mode; the lasting marks are in changeMarks.spec.ts (ADR 0834). */
const FADE: HelloResult = { ...DEFAULT_HELLO, settings: { ...DEFAULT_HELLO.settings, changeMarks: 'fade' } };
const REDUCED: HelloResult = { ...FADE, theme: { ...DEFAULT_HELLO.theme, reducedMotion: true } };
const ANIMATED: HelloResult = { ...FADE, theme: { ...DEFAULT_HELLO.theme, reducedMotion: false } };

test.describe('changed-row highlight in the CSV table view', () => {
  test('marks the rows a reload changed, inserted and deleted, then clears them', async ({ page }) => {
    const env = await openEditorPage(page, { hello: FADE });
    await open(page, csv(10));
    // r3 changes; a record is inserted after r6 (the edit starts on r6's line, so r6 is marked too, as the Markdown preview marks a block an edit starts in).
    await reload(page, [replaceLine(rowLine(3), rowText(3).length, 'r3,CHANGED'), { range: { startLine: rowLine(6), startColumn: rowText(6).length + 1, endLine: rowLine(6), endColumn: rowText(6).length + 1 }, text: '\nnew,row' }]);
    await expect.poll(() => marked(page)).toEqual(['r3', 'r6', 'new']);
    expect(await headerMarked(page)).toBe(false);
    await expect(page.locator('#folio-preview tr.folio-changed')).toHaveCount(0, { timeout: 5000 });
    await expect(page.locator('#folio-preview [data-folio-changed]')).toHaveCount(0);

    // Deleting r8's whole line marks the record that moved into its place (r9), the same rule as the preview.
    const line8 = rowLine(8) + 1; // one line was inserted above
    await reload(page, [{ range: { startLine: line8, startColumn: 1, endLine: line8 + 1, endColumn: 1 }, text: '' }]);
    await expect.poll(() => marked(page)).toEqual(['r9']);
    await expect(page.locator('#folio-preview tr.folio-changed')).toHaveCount(0, { timeout: 5000 });
    expect(env.errors).toEqual([]);
  });

  test('marks the header row when the header changed, and not the body', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page, csv(5));
    await reload(page, [replaceLine(1, 'id,name'.length, 'key,label')]);
    await expect.poll(() => headerMarked(page)).toBe(true);
    await expect(page.locator('#folio-preview thead th button').first()).toHaveText('key');
    expect(await marked(page)).toEqual([]);
  });

  test('highlight false marks nothing', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page, csv(5));
    await reload(page, [replaceLine(rowLine(2), rowText(2).length, 'r2,quiet')], false);
    await expect(page.locator('#folio-preview tbody tr').nth(1)).toContainText('quiet');
    expect(await marked(page)).toEqual([]);
    expect(await headerMarked(page)).toBe(false);
  });

  test('a sorted view marks the right rows (by source line, not by row index)', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page, 'n,label\n30,c\n10,a\n20,b\n');
    await page.locator('#folio-preview thead th button').first().click();
    await expect.poll(() => page.locator('#folio-preview tbody tr td:first-of-type').allTextContents()).toEqual(['10', '20', '30']);
    // Line 2 holds "30,c", which sorts last; change it to 5 so it sorts first. The marked row is the one that holds 5.
    await reload(page, [replaceLine(2, '30,c'.length, '5,c')]);
    await expect.poll(() => marked(page)).toEqual(['5']);
    await expect(page.locator('#folio-preview tbody tr').first().locator('td').first()).toHaveText('5');
    await expect(page.locator('#folio-preview tr.folio-changed')).toHaveCount(0, { timeout: 5000 });
    // The sort is still active and the document unchanged by it.
    await expect(page.locator('#folio-preview thead th').nth(1)).toHaveAttribute('aria-sort', 'ascending');
  });

  test('rows not on the shown page are not marked, and the table keeps its scroll position', async ({ page }) => {
    await openEditorPage(page, { hello: FADE });
    await open(page, csv(2400));
    await expect(page.locator('#folio-preview .folio-csv-more')).toContainText('Showing the first 2,000 of 2,400 rows.');
    // Scroll down inside the shown page, then reload rows both in view and beyond the page.
    const target = page.locator('#folio-preview tbody tr[data-source-start="1201"]');
    await target.scrollIntoViewIfNeeded();
    const top = (): Promise<number> => page.locator('#folio-preview').evaluate((e) => e.scrollTop);
    const before = await top();
    expect(before).toBeGreaterThan(1000);
    await reload(page, [replaceLine(rowLine(1200), rowText(1200).length, 'r1200,CHANGED'), replaceLine(rowLine(2300), rowText(2300).length, 'r2300,CHANGED')]);
    await expect.poll(() => marked(page)).toEqual(['r1200']);
    expect(Math.abs((await top()) - before)).toBeLessThanOrEqual(2);
    await expect(page.locator('#folio-preview tr.folio-changed')).toHaveCount(0, { timeout: 5000 });
    expect(Math.abs((await top()) - before)).toBeLessThanOrEqual(2);
    await expect(page.locator('#folio-preview tbody tr[data-source-start="1201"] td').nth(1)).toHaveText('CHANGED');
  });

  test('fades normally, and only shows the tint without animation under reduced motion (OS preference or host flag)', async ({ page }) => {
    await openEditorPage(page, { hello: ANIMATED });
    await page.emulateMedia({ reducedMotion: 'no-preference' });
    await open(page, csv(5));
    const animation = (): Promise<string> => page.locator('#folio-preview tr.folio-changed > td').first().evaluate((e) => getComputedStyle(e).animationName);
    await reload(page, [replaceLine(rowLine(2), rowText(2).length, 'r2,x')]);
    await expect.poll(animation).toBe('folio-changed-row-fade');
    await expect(page.locator('#folio-preview tr.folio-changed')).toHaveCount(0, { timeout: 5000 });

    await page.emulateMedia({ reducedMotion: 'reduce' });
    await reload(page, [replaceLine(rowLine(2), 'r2,x'.length, 'r2,y')]);
    await expect.poll(animation).toBe('none');
    // The tint is still painted (a non-empty shadow), only the fade is skipped.
    expect(await page.locator('#folio-preview tr.folio-changed > td').first().evaluate((e) => getComputedStyle(e).boxShadow)).not.toBe('none');
    await expect(page.locator('#folio-preview tr.folio-changed')).toHaveCount(0, { timeout: 5000 });
  });

  test('the host reduced-motion flag turns the animation off too', async ({ page }) => {
    await openEditorPage(page, { hello: REDUCED });
    await page.emulateMedia({ reducedMotion: 'no-preference' });
    await open(page, csv(5));
    await reload(page, [replaceLine(rowLine(2), rowText(2).length, 'r2,x')]);
    await expect(page.locator('#folio-preview tr.folio-changed > td').first()).toBeAttached();
    expect(await page.locator('#folio-preview tr.folio-changed > td').first().evaluate((e) => getComputedStyle(e).animationName)).toBe('none');
  });
});
