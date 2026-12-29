/**
 * The live log view (folio-d64.8, ADR 0874) in the real page: following the end, reading while the file grows, filters, hostile
 * content, many lines, the keyboard. The fake host sends what `DocumentTabViewModel` sends for a reload.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, TextEdit } from '../../src/bridge/protocol';
import { openEditorPage, waitRendered } from './harness';

const PANE = '#folio-preview';
const ROW = `${PANE} .folio-log-row`;
const SUMMARY = `${PANE} .folio-log-summary`;
const PAUSED = `${PANE} .folio-log-end`;

async function request(page: Page, type: string, payload: unknown): Promise<{ payload?: unknown; error?: { code: string; message: string } }> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

const emit = (page: Page, type: string, payload: unknown): Promise<void> => page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);

async function open(page: Page, content: string, options: Partial<DocOpenPayload> = {}, mode = 'rendered'): Promise<void> {
  const payload: DocOpenPayload = { docId: 'd1', displayName: 'run.log', languageId: 'log', newLineEol: 'lf', content, version: 1, readOnly: false, ...options };
  await request(page, 'doc.open', payload);
  await waitRendered(page, 1);
  await emit(page, 'view.setMode', { docId: payload.docId, mode });
  await expect(page.locator(`${PANE} .folio-log`)).toBeVisible();
  await settled(page);
}

/** The pane shows the document's version, and a frame has passed (scroll events). */
async function settled(page: Page): Promise<void> {
  await expect(page.locator('html')).toHaveAttribute('data-folio-render-state', 'complete');
  await page.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
}

async function reload(page: Page, edits: TextEdit[], followEnd = true): Promise<void> {
  const current = ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;
  const reply = await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: current, edits, reason: 'reload', highlight: false, keepScroll: true, followEnd });
  expect(reply.error).toBeUndefined();
  await settled(page);
}

/** Adds `text` after a document whose last line, `lines` + 1, is empty. */
const append = (page: Page, lines: number, text: string, followEnd = true): Promise<void> =>
  reload(page, [{ range: { startLine: lines + 1, startColumn: 1, endLine: lines + 1, endColumn: 1 }, text }], followEnd);

const log = (count: number, from = 1): string => Array.from({ length: count }, (_, i) => `04:00:00 ${(from + i) % 10 === 0 ? 'ERROR' : 'INFO'} line ${String(from + i)}\n`).join('');

/** The numbers of the lines that are wholly in view, below the filter bar. */
async function inView(page: Page): Promise<number[]> {
  return page.evaluate(() => {
    const pane = document.querySelector('#folio-preview') as HTMLElement;
    const top = (pane.querySelector('.folio-log-bar') as HTMLElement).getBoundingClientRect().bottom;
    const bottom = pane.getBoundingClientRect().bottom;
    return [...pane.querySelectorAll<HTMLElement>('.folio-log-row')]
      .filter((r) => r.getBoundingClientRect().top >= top - 1 && r.getBoundingClientRect().bottom <= bottom + 1)
      .map((r) => Number(r.dataset['folioLine']));
  });
}

const scrollTo = async (page: Page, top: number): Promise<void> => {
  await page.locator(PANE).evaluate((p, t) => {
    p.scrollTop = t;
  }, top);
  await settled(page);
};

/** Where a line's row is on the screen. */
const topOf = (page: Page, line: number): Promise<number> => page.locator(`${ROW}[data-folio-line="${String(line)}"]`).evaluate((r) => Math.round(r.getBoundingClientRect().top));

test.describe('log view', () => {
  test('opens at the end, follows it, pauses when the reader scrolls up and goes on at the end', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, log(500), { followEnd: true });
    expect((await inView(page)).at(-1)).toBe(500);
    await expect(page.locator(PAUSED)).toBeHidden();
    await append(page, 500, log(3, 501));
    expect((await inView(page)).at(-1)).toBe(503);
    await expect(page.locator(SUMMARY)).toHaveText('503 lines');

    await scrollTo(page, 2200);
    const before = await inView(page);
    const place = await topOf(page, before[3] ?? 0);
    await expect(page.locator(PAUSED)).toBeVisible();
    await append(page, 503, log(50, 504));
    expect(await inView(page)).toEqual(before);
    expect(await topOf(page, before[3] ?? 0)).toBe(place);
    await expect(page.locator(SUMMARY)).toHaveText('553 lines');

    await page.locator(PAUSED).click();
    await settled(page);
    expect((await inView(page)).at(-1)).toBe(553);
    await expect(page.locator(PAUSED)).toBeHidden();
    await append(page, 553, log(1, 554));
    expect((await inView(page)).at(-1)).toBe(554);
    expect(env.errors).toEqual([]);
  });

  test('without Follow end it opens at the start and stays where it is', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(300));
    expect((await inView(page))[0]).toBe(1);
    await scrollTo(page, 1e9);
    const before = await inView(page);
    expect(before.at(-1)).toBe(300);
    await append(page, 300, log(10, 301), false);
    expect(await inView(page)).toEqual(before);
    await expect(page.locator(PAUSED)).toBeHidden();
  });

  test('text added at the end leaves the selection, the focus and an opened row alone', async ({ page }) => {
    await openEditorPage(page);
    const json = (n: number): string => `{"time":"t${String(n)}","level":"info","msg":"message ${String(n)}","id":12345678901234567890}\n`;
    await open(page, Array.from({ length: 200 }, (_, i) => json(i + 1)).join(''), { languageId: 'jsonl', displayName: 'run.jsonl', followEnd: true });
    await scrollTo(page, 1100);
    const first = (await inView(page))[2] ?? 0;
    const row = page.locator(`${ROW}[data-folio-line="${String(first)}"]`);
    await row.focus();
    await page.keyboard.press('Enter');
    await settled(page);
    await expect(row.locator('.folio-log-detail')).toContainText('"id": 12345678901234567890');
    await page.evaluate((line) => {
      const text = (n: number): Node => document.querySelector(`.folio-log-row[data-folio-line="${String(n)}"] .folio-log-text`)?.firstChild as Node;
      window.getSelection()?.setBaseAndExtent(text(line), 2, text(line + 2), 4);
    }, first);
    const place = await topOf(page, first);
    const selected = await page.evaluate(() => window.getSelection()?.toString());
    await append(page, 200, json(201) + json(202));
    await expect(page.locator(SUMMARY)).toHaveText('202 lines');
    expect(await topOf(page, first)).toBe(place);
    await expect(row).toBeFocused();
    await expect(row).toHaveAttribute('aria-expanded', 'true');
    expect(await page.evaluate(() => window.getSelection()?.toString())).toBe(selected);

    // Scrolled far away, the focused row and the selection are still there.
    await scrollTo(page, 1e9);
    await expect(row).toBeFocused();
    expect(await page.evaluate(() => window.getSelection()?.toString())).not.toBe('');
  });

  test('a filter shows its matches in what is added and follows the end of them', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(1000), { followEnd: true });
    await page.getByRole('searchbox', { name: 'Filter lines' }).fill('LINE 1');
    await expect(page.locator(SUMMARY)).toHaveText('112 of 1,000 lines');
    await page.getByRole('combobox', { name: 'Level' }).selectOption({ label: 'Errors' });
    await expect(page.locator(SUMMARY)).toHaveText('12 of 1,000 lines');
    expect(await inView(page)).toEqual([10, 100, 110, 120, 130, 140, 150, 160, 170, 180, 190, 1000]);
    await page.evaluate(() => {
      // The rows must be right at once, not after the next scroll event.
      const summary = document.querySelector('.folio-log-summary') as HTMLElement;
      new MutationObserver(() => {
        (window as { firstRow?: string | undefined }).firstRow = document.querySelector<HTMLElement>('.folio-log-row')?.dataset['folioLine'];
      }).observe(summary, { childList: true });
    });
    await expect(page.locator(SUMMARY)).toHaveText('12 of 1,000 lines');
    await page.getByRole('combobox', { name: 'Level' }).selectOption({ label: 'All levels' });
    await scrollTo(page, 1e9);
    await page.getByRole('combobox', { name: 'Level' }).selectOption({ label: 'Errors' });
    await expect(page.locator(SUMMARY)).toHaveText('12 of 1,000 lines');
    expect(await page.evaluate(() => (window as { firstRow?: string }).firstRow)).toBe('10');
    await page.getByRole('combobox', { name: 'Level' }).selectOption({ label: 'All levels' });
    await expect(page.locator(SUMMARY)).toHaveText('112 of 1,000 lines');
    await scrollTo(page, 1e9);
    await append(page, 1000, log(50, 1001));
    await expect(page.locator(SUMMARY)).toHaveText('162 of 1,050 lines');
    expect((await inView(page)).at(-1)).toBe(1050);

    await page.getByRole('searchbox', { name: 'Filter lines' }).press('Escape');
    await expect(page.locator(SUMMARY)).toHaveText('1,050 lines');
  });

  test('a rewritten and a shortened file show the new lines', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(300), { followEnd: true });
    await reload(page, [{ range: { startLine: 1, startColumn: 1, endLine: 301, endColumn: 1 }, text: 'fresh start\nsecond\n' }]);
    await expect(page.locator(SUMMARY)).toHaveText('2 lines');
    await expect(page.locator(`${ROW} .folio-log-text`)).toHaveText(['fresh start', 'second']);
  });

  test('what the file holds stays text', async ({ page }) => {
    const env = await openEditorPage(page);
    const hostile = '<img src="https://evil.example/x.png" onerror="window.pwned=1"><script>window.pwned=1</script><a href="https://evil.example">x</a>';
    const lines = [hostile, `\u001b[31mred\u001b[0m \u001b]8;;https://evil.example\u0007link\u001b]8;;\u0007`, JSON.stringify({ msg: hostile, level: hostile, time: hostile }), '{"__proto__":{"a":1},"msg":"p"}', 'a\u0000b\u202ec'];
    await open(page, `${lines.join('\n')}\n`, { languageId: 'jsonl', displayName: 'x.jsonl' });
    await expect(page.locator(`${ROW} .folio-log-text`).first()).toHaveText(hostile);
    await expect(page.locator(`${ROW} .folio-log-text`).nth(1)).toHaveText('red link');
    await page.locator(`${ROW} .folio-log-toggle`).nth(2).click();
    await expect(page.locator(`${ROW} .folio-log-detail`)).toContainText('<img src=');
    expect(await page.locator(`${PANE} .folio-log-rows :is(img, script, a, iframe)`).count()).toBe(0);
    expect(await page.evaluate(() => (window as { pwned?: number }).pwned)).toBeUndefined();
    expect(env.errors).toEqual([]);
  });

  test('stays small and in order with many lines, at 150 % too', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(100_000));
    expect(await page.locator(ROW).count()).toBeLessThan(150);
    await page.locator(ROW).first().focus();
    await page.keyboard.press('End');
    await settled(page);
    await expect(page.locator(`${ROW}[data-folio-line="100000"]`)).toBeFocused();
    expect((await inView(page)).at(-1)).toBe(100_000);
    await page.evaluate(() => {
      (document.querySelector('.folio-pane-preview')?.parentElement as HTMLElement).style.setProperty('--folio-content-zoom', '1.5');
    });
    await settled(page);
    await scrollTo(page, 660_000);
    const lines = await inView(page);
    expect(lines[0]).toBeGreaterThan(19_990);
    expect(lines[0]).toBeLessThan(20_010);
    expect(lines).toEqual(lines.map((_, i) => (lines[0] ?? 0) + i));
    await page.getByRole('searchbox', { name: 'Filter lines' }).fill('line 99999');
    await expect(page.locator(SUMMARY)).toHaveText('1 of 100,000 lines');
  });

  test('copies selected rows that are not on screen', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(2000));
    await page.locator(ROW).first().focus();
    await page.keyboard.press('ControlOrMeta+a');
    const copied = await page.evaluate(() => {
      const data = new DataTransfer();
      document.querySelector('.folio-log-row')?.dispatchEvent(new ClipboardEvent('copy', { clipboardData: data, bubbles: true, cancelable: true }));
      return data.getData('text/plain');
    });
    expect(`${copied}\n`).toBe(log(2000));
  });

  test('keeps the place when an opened row, the window and the view change', async ({ page }) => {
    await openEditorPage(page);
    await open(page, `${'word '.repeat(2000)}\n${log(500)}`);
    await scrollTo(page, 4400);
    const before = await inView(page);
    await emit(page, 'view.setMode', { docId: 'd1', mode: 'raw' });
    await emit(page, 'view.setMode', { docId: 'd1', mode: 'rendered' });
    await settled(page);
    expect((await inView(page))[0]).toBe(before[0]);
    await page.setViewportSize({ width: 700, height: 500 });
    await settled(page);
    expect((await inView(page))[0]).toBe(before[0]);

    await scrollTo(page, 0);
    await page.locator(`${ROW} .folio-log-toggle`).first().click();
    await settled(page);
    const [first, second] = await Promise.all([1, 2].map((n) => page.locator(`${ROW}[data-folio-line="${String(n)}"]`).boundingBox()));
    expect(first?.height).toBeGreaterThan(100);
    expect(Math.abs((first?.y ?? 0) + (first?.height ?? 0) - (second?.y ?? 0))).toBeLessThan(1.5);
  });

  test('Split scrolls both sides together, but not while a filter is on', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(1000), {}, 'split');
    const editorTop = (): Promise<number> => page.locator('#folio-editor .line-numbers').evaluateAll((els) => Math.min(...els.map((e) => Number(e.textContent)).filter((n) => n > 0)));
    await page.locator(PANE).hover();
    await page.mouse.wheel(0, 8800);
    await expect.poll(async () => (await inView(page))[0]).toBeGreaterThan(300);
    await expect.poll(async () => Math.abs((await editorTop()) - ((await inView(page))[0] ?? 0))).toBeLessThan(6);
    await page.getByRole('searchbox', { name: 'Filter lines' }).fill('line');
    await expect(page.locator(SUMMARY)).toHaveText('1,000 of 1,000 lines');
    const place = await editorTop();
    await page.locator(PANE).hover();
    await page.mouse.wheel(0, 4400);
    await settled(page);
    expect(await editorTop()).toBe(place);
  });

  test('Find goes to the filter, and Find Next to the next match', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(200));
    await emit(page, 'editor.action', { docId: 'd1', action: 'find:preview:ERROR' });
    await expect(page.getByRole('searchbox', { name: 'Filter lines' })).toBeFocused();
    await expect(page.locator(SUMMARY)).toHaveText('20 of 200 lines');
    await expect(page.locator('.folio-find-bar')).toBeHidden();
    await emit(page, 'editor.action', { docId: 'd1', action: 'findNext:preview' });
    await expect(page.locator(`${ROW}[data-folio-line="10"]`)).toBeFocused();
    await emit(page, 'editor.action', { docId: 'd1', action: 'findNext:preview' });
    await expect(page.locator(`${ROW}[data-folio-line="20"]`)).toBeFocused();
  });

  test('marks the lines a reload added and F8 goes to them', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(300));
    const version = ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;
    await request(page, 'doc.applyEdits', {
      docId: 'd1',
      baseVersion: version,
      edits: [{ range: { startLine: 200, startColumn: 1, endLine: 200, endColumn: 1 }, text: 'new line\n' }],
      reason: 'reload',
      highlight: true,
      keepScroll: true,
    });
    await settled(page);
    await page.locator(ROW).first().focus();
    await page.keyboard.press('F8');
    const row = page.locator(`${ROW}[data-folio-line="200"]`);
    await expect(row).toBeFocused();
    await expect(row).toHaveAttribute('data-folio-changed', 'true');
    await expect(row).toContainText('new line');
  });

  test('Escape first empties the filter and keeps the change marks, then clears the marks', async ({ page }) => {
    await openEditorPage(page);
    await open(page, log(30));
    const version = ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;
    await request(page, 'doc.applyEdits', {
      docId: 'd1',
      baseVersion: version,
      edits: [{ range: { startLine: 20, startColumn: 1, endLine: 20, endColumn: 1 }, text: 'new line\n' }],
      reason: 'reload',
      highlight: true,
      keepScroll: true,
    });
    await settled(page);
    const marked = page.locator(`${ROW}[data-folio-changed="true"]`);
    const filter = page.getByRole('searchbox', { name: 'Filter lines' });
    await filter.fill('new');
    await expect(page.locator(SUMMARY)).toHaveText('1 of 31 lines');
    await expect(marked).toHaveCount(1);

    await filter.press('Escape');
    await expect(filter).toHaveValue('');
    await expect(page.locator(SUMMARY)).toHaveText('31 lines');
    await expect(marked).toHaveCount(1);

    await filter.press('Escape');
    await expect(marked).toHaveCount(0);
    await expect(filter).toBeFocused();
  });
});
