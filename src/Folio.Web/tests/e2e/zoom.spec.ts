/**
 * Content zoom and interface scale in the built editor page (folio-4x5.16, ADR 0734), in Edge against the fake host of
 * harness.ts: the preview and the CSV table follow the view's zoom (keys, Ctrl+wheel, `view.setZoom`), Ctrl+0 goes back to
 * `editor.zoom`, Split scroll sync stays right at 200%, the diff view takes the zoomed font, the page's bars follow the
 * interface scale, and an HTML export never carries the screen zoom.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ExportHtmlResult, ViewStatePayload } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, waitRendered, type HostMessage } from './harness';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures');
const fixture = (name: string): string => readFileSync(resolve(FIXTURES, name), 'utf8');

function payload(content: string, languageId = 'markdown', docId = 'd1'): DocOpenPayload {
  return { docId, displayName: languageId === 'csv' ? 'test.csv' : 'test.md', languageId, newLineEol: 'lf', content, version: 1, readOnly: false };
}

async function open(page: Page, content: string, mode: 'raw' | 'rendered' | 'split', languageId = 'markdown'): Promise<void> {
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload(content, languageId));
  await page.evaluate((m) => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: m }), mode);
  await waitRendered(page, 1);
}

async function setZoom(page: Page, zoom: number): Promise<void> {
  await page.evaluate((z) => window.__folioHost.emit('view.setZoom', { docId: 'd1', zoom: z }), zoom);
  await expect(page.locator('#app')).toHaveAttribute('data-folio-zoom', String(zoom));
}

async function lastViewState(page: Page): Promise<ViewStatePayload['state'] | undefined> {
  return ((await page.evaluate(() => window.__folioHost.events('view.state'))) as ViewStatePayload[]).at(-1)?.state;
}

/** The height of the first match, or 0 while it is not laid out (Monaco re-renders its lines after a font change); for polls. */
async function heightOrZero(page: Page, selector: string): Promise<number> {
  const box = await page.locator(selector).first().boundingBox();
  return box?.height ?? 0;
}

async function height(page: Page, selector: string): Promise<number> {
  const box = await page.locator(selector).first().boundingBox();
  if (box === null) throw new Error(`${selector} is not laid out`);
  return box.height;
}

/** Source line of the first preview block whose bottom is below the pane's top edge. */
async function previewTopLine(page: Page): Promise<number> {
  return page.evaluate(() => {
    const pane = document.getElementById('folio-preview');
    if (pane === null) return -1;
    const top = pane.getBoundingClientRect().top;
    for (const el of pane.querySelectorAll('.folio-markdown > [data-source-start]')) {
      if (el.getBoundingClientRect().bottom > top + 1) return Number(el.getAttribute('data-source-start'));
    }

    return -1;
  });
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

const DOC = ['# Zoom check', '', 'A paragraph of text that is long enough to wrap when it is drawn twice as large.', '', '- one', '- two', ''].join('\n');

test.describe('content zoom', () => {
  test('the rendered view zooms with Ctrl+=, Ctrl+-, Ctrl+wheel and view.setZoom; Ctrl+0 returns to editor.zoom', async ({ page }) => {
    const env = await openEditorPage(page, { hello: { ...DEFAULT_HELLO, settings: { ...DEFAULT_HELLO.settings, defaultZoom: 1.25 } } });
    await open(page, DOC, 'rendered');
    const base = await height(page, '#folio-preview h1');

    await page.locator('#folio-preview').click({ position: { x: 20, y: 200 } });
    await page.keyboard.press('ControlOrMeta+Equal');
    await page.keyboard.press('ControlOrMeta+Equal');
    await page.keyboard.press('ControlOrMeta+Equal');
    await expect(page.locator('#app')).toHaveAttribute('data-folio-zoom', '1.5');
    expect((await height(page, '#folio-preview h1')) / base).toBeCloseTo(1.5, 1);
    await expect.poll(async () => (await lastViewState(page))?.zoom).toBe(1.5);

    await page.keyboard.press('ControlOrMeta+Minus');
    await expect(page.locator('#app')).toHaveAttribute('data-folio-zoom', '1.25');
    await page.keyboard.press('ControlOrMeta+0');
    await expect(page.locator('#app')).toHaveAttribute('data-folio-zoom', '1.25');
    await setZoom(page, 1);

    await page.keyboard.down('Control');
    await wheel(page, '#folio-preview', 1, -100);
    await expect(page.locator('#app')).toHaveAttribute('data-folio-zoom', '1.1');
    await wheel(page, '#folio-preview', 1, 100);
    await expect(page.locator('#app')).toHaveAttribute('data-folio-zoom', '1');
    await page.keyboard.up('Control');

    await setZoom(page, 2);
    expect((await height(page, '#folio-preview h1')) / base).toBeCloseTo(2, 1);
    await expect.poll(async () => (await lastViewState(page))?.zoom).toBe(2);
    // The page itself never zooms (the browser's own zoom is off): only the content of the pane.
    expect(await page.evaluate(() => window.devicePixelRatio)).toBe(1);
    expect(env.errors).toEqual([]);
  });

  test('the CSV table follows the zoom', async ({ page }) => {
    await openEditorPage(page);
    await open(page, fixture('data/sample.csv'), 'rendered', 'csv');
    const row = '#folio-preview .folio-csv tbody tr';
    const base = await height(page, row);
    await setZoom(page, 2);
    expect((await height(page, row)) / base).toBeCloseTo(2, 1);
  });

  test('the editor font and the diff view follow the zoom', async ({ page }) => {
    await openEditorPage(page);
    await open(page, DOC, 'raw');
    // Monaco lays out its lines after open and may re-render them at any time, so the height is taken from the poll that saw
    // a laid-out line rather than measured again (a second lookup could land between two renders and find no line).
    let base = 0;
    await expect.poll(async () => (base = await heightOrZero(page, '#folio-editor .view-line'))).toBeGreaterThan(0);
    await setZoom(page, 2);
    await expect.poll(async () => (await heightOrZero(page, '#folio-editor .view-line')) / base).toBeGreaterThan(1.8);

    const reply: HostMessage = await page.evaluate(() => window.__folioHost.request('diff.open', { docId: 'd1', diskText: '# Zoom\n' }));
    expect(reply.error).toBeUndefined();
    await expect(page.locator('#folio-diff')).toHaveAttribute('data-folio-diff-hunks', /\d+/);
    // Lines are compared with the editor's line at 100% (same font), polled: the diff editor lays its lines out after it opened.
    const diffLine = '#folio-diff .editor.modified .view-line';
    await expect.poll(async () => (await heightOrZero(page, diffLine)) / base).toBeGreaterThan(1.8);
    await setZoom(page, 1);
    await expect.poll(async () => (await heightOrZero(page, diffLine)) / base).toBeGreaterThan(0.8);
    await expect.poll(async () => (await heightOrZero(page, diffLine)) / base).toBeLessThan(1.2);
  });

  test('split scroll sync stays right at 200%', async ({ page }) => {
    await openEditorPage(page);
    await open(page, fixture('markdown/long-document.md'), 'split');
    await setZoom(page, 2);
    await page.waitForTimeout(300);

    await wheel(page, '#folio-editor', 60);
    await expect.poll(async () => (await lastViewState(page))?.firstVisibleLine ?? 1, { timeout: 5000 }).toBeGreaterThan(60);
    await page.waitForTimeout(400);
    const editorLine = (await lastViewState(page))?.firstVisibleLine ?? 0;
    const previewLine = await previewTopLine(page);
    console.log(`[zoom sync] 200%: editor top line ${String(editorLine)} -> preview top block line ${String(previewLine)}`);
    // Read again until both sides are there: a slow machine is still scrolling after the wait above.
    await expect.poll(async () => Math.abs((await previewTopLine(page)) - ((await lastViewState(page))?.firstVisibleLine ?? 1e6))).toBeLessThanOrEqual(12);

    await wheel(page, '#folio-preview', 30, 300);
    await page.waitForTimeout(500);
    const previewLine2 = await previewTopLine(page);
    await expect.poll(async () => (await lastViewState(page))?.firstVisibleLine ?? 0, { timeout: 5000 }).toBeGreaterThan(editorLine + 20);
    const editorLine2 = (await lastViewState(page))?.firstVisibleLine ?? 0;
    console.log(`[zoom sync] 200%: preview top block line ${String(previewLine2)} -> editor top line ${String(editorLine2)}`);
    // Read again until both sides are there: a slow machine is still scrolling after the wait above.
    await expect.poll(async () => Math.abs((await previewTopLine(page)) - ((await lastViewState(page))?.firstVisibleLine ?? 1e6))).toBeLessThanOrEqual(12);
  });

  test('an HTML export of a zoomed view carries no zoom', async ({ page }) => {
    await openEditorPage(page);
    await open(page, DOC, 'rendered');
    await setZoom(page, 3);
    const reply: HostMessage = await page.evaluate(() => window.__folioHost.request('export.html', { docId: 'd1' }));
    expect(reply.error).toBeUndefined();
    const html = (reply.payload as ExportHtmlResult).html;
    expect(html).toContain('Zoom check');
    expect(html).not.toContain('--folio-content-zoom');
    expect(html).not.toMatch(/zoom:\s*3/);
  });
});

test.describe('interface scale', () => {
  test("the page's own bars follow interface scale; the document does not", async ({ page }) => {
    await openEditorPage(page, { hello: { ...DEFAULT_HELLO, settings: { ...DEFAULT_HELLO.settings, interfaceScale: 1.5 } } });
    await open(page, DOC, 'rendered');
    await expect(page.locator('html')).toHaveAttribute('data-folio-ui-scale', '1.5');
    const zoomOf = (selector: string): Promise<string> => page.locator(selector).evaluate((e) => getComputedStyle(e).zoom);
    expect(await zoomOf('.folio-diff-bar')).toBe('1.5');
    expect(await zoomOf('.folio-remote-bar')).toBe('1.5');
    expect(await zoomOf('#folio-preview .folio-markdown')).toBe('1');

    await page.evaluate((s) => window.__folioHost.emit('settings.changed', s), { ...DEFAULT_HELLO.settings, interfaceScale: 2 });
    await expect(page.locator('html')).toHaveAttribute('data-folio-ui-scale', '2');
    expect(await zoomOf('.folio-diff-bar')).toBe('2');
  });
});
