/**
 * The notebook view (folio-d64.9, ADR 0875) in the real page: every kind of output, live updates that keep the reader's place, a file that is
 * being written, and hostile outputs. The whole hostile corpus is in sanitize.spec.ts.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload } from '../../src/bridge/protocol';
import { code, md, nb, prints, shows } from '../unit/notebook/helpers';
import { openEditorPage, waitRendered } from './harness';

const PANE = '#folio-preview';
const CELL = `${PANE} .folio-markdown > [data-folio-nb]`;
// A red PNG of 2 x 1 pixels.
const PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAIAAAB7QOjdAAAADElEQVR42mP4z8AAAAMBAQAY3Y2wAAAAAElFTkSuQmCC';

async function request(page: Page, type: string, payload: unknown): Promise<{ payload?: unknown; error?: { code: string; message: string } }> {
  return page.evaluate(([t, p]) => window.__folioHost.request(t, p), [type, payload] as const);
}

const emit = (page: Page, type: string, payload: unknown): Promise<void> => page.evaluate(([t, p]) => window.__folioHost.emit(t, p), [type, payload] as const);

async function settled(page: Page): Promise<void> {
  await expect(page.locator('html')).toHaveAttribute('data-folio-render-state', 'complete');
  await page.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
}

async function open(page: Page, content: string, mode = 'rendered'): Promise<void> {
  const payload: DocOpenPayload = { docId: 'd1', displayName: 'a.ipynb', languageId: 'ipynb', newLineEol: 'lf', content, version: 1, readOnly: false };
  await request(page, 'doc.open', payload);
  await waitRendered(page, 1);
  await emit(page, 'view.setMode', { docId: 'd1', mode });
  await settled(page);
}

/** The file changed: the whole text is replaced, the hardest case for keeping the place. */
async function reload(page: Page, from: string, to: string): Promise<void> {
  const current = ((await request(page, 'doc.getText', { docId: 'd1' })).payload as { version: number }).version;
  const lines = from.split('\n');
  const range = { startLine: 1, startColumn: 1, endLine: lines.length, endColumn: (lines.at(-1) ?? '').length + 1 };
  const reply = await request(page, 'doc.applyEdits', { docId: 'd1', baseVersion: current, edits: [{ range, text: to }], reason: 'reload', highlight: false, keepScroll: true });
  expect(reply.error).toBeUndefined();
  await settled(page);
}

const lines = (n: number): string => Array.from({ length: n }, (_, i) => `line ${String(i + 1)}`).join('\n');
const top = (page: Page, selector: string): Promise<number> => page.locator(selector).first().evaluate((e) => Math.round(e.getBoundingClientRect().top));

test.describe('notebook view', () => {
  test('draws text, code, outputs, formulas, diagrams and pictures', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, nb([
      md('# Report\n\n$x^2$\n\n```mermaid\ngraph TD; A-->B\n```\n\n![a](attachment:p.png)', { attachments: { 'p.png': { 'image/png': PNG } } }),
      code('def f():\n    return 1', [prints('hi\n'), shows({ 'image/png': PNG }), shows({ 'text/html': '<table><tr><td>7</td></tr></table>' }), shows({ 'image/svg+xml': '<svg width="30" height="20"><rect width="30" height="20"/></svg>' }), { output_type: 'error', ename: 'E', evalue: 'v', traceback: ['trace'] }]),
    ]));
    await expect(page.locator(`${PANE} h1`)).toHaveText('Report');
    await expect(page.locator(`${PANE} .katex`)).toHaveCount(1);
    await expect(page.locator(`${PANE} [data-folio-block="mermaid"] svg, ${PANE} [data-folio-block="mermaid"] iframe`).first()).toBeVisible();
    await expect(page.locator(`${PANE} [data-folio-nb="prompt"]`)).toHaveText('[1]');
    await expect(page.locator(`${PANE} td`)).toHaveText('7');
    await expect(page.locator(`${PANE} [data-folio-nb="error"]`)).toContainText('trace');
    const widths = await page.locator(`${PANE} img`).evaluateAll(async (all) => {
      await Promise.all(all.map((i) => (i as HTMLImageElement).decode()));
      return all.map((i) => (i as HTMLImageElement).naturalWidth);
    });
    expect(widths).toEqual([2, 2, 30]);
    // The colours of the code come from Shiki.
    expect(await page.locator(`${PANE} [data-folio-nb="in"] pre span span`).evaluateAll((s) => new Set(s.map((e) => getComputedStyle(e).color)).size)).toBeGreaterThan(1);
    expect(env.errors).toEqual([]);
  });

  test('a new output above and in the cell being read keeps the reader’s place', async ({ page }) => {
    await openEditorPage(page);
    const make = (first: number, second: number): string => nb([code('a', [prints(lines(first))], { id: 'a' }), code('b', [prints(lines(second))], { id: 'b' }), md(lines(300).replaceAll('\n', '\n\n'), { id: 'c' })]);
    const one = make(30, 100);
    await open(page, one);
    const out = `${PANE} [data-folio-cell="b"] [data-folio-nb="out"]`;
    await page.locator(out).evaluate((e) => {
      const pane = document.querySelector('#folio-preview') as HTMLElement;
      pane.scrollTop += e.getBoundingClientRect().top - pane.getBoundingClientRect().top + 400; // some lines into the output
    });
    await settled(page);
    const before = await top(page, out);
    const two = make(120, 100); // the cell above grows
    await reload(page, one, two);
    expect(Math.abs((await top(page, out)) - before)).toBeLessThanOrEqual(1);
    await reload(page, two, make(120, 150)); // the cell being read is drawn again
    expect(Math.abs((await top(page, out)) - before)).toBeLessThanOrEqual(1);
  });

  test('a half-written file keeps the last good view and the place, with a notice in sight', async ({ page }) => {
    await openEditorPage(page);
    const text = nb([md(lines(300).replaceAll('\n', '\n\n')), code('x = 1')]);
    await open(page, text);
    await page.locator(PANE).evaluate((p) => {
      p.scrollTop = 3000;
    });
    await settled(page);
    const first = `${CELL} p:nth-of-type(90)`;
    const before = await top(page, first);
    const half = text.slice(0, 2000);
    await reload(page, text, half);
    await expect(page.locator(CELL)).toHaveCount(2);
    await expect(page.locator(`${PANE} .folio-preview-notice`)).toBeInViewport();
    await expect(page.locator(`${PANE} .folio-preview-notice`)).toContainText('last version that could be read');
    expect(Math.abs((await top(page, first)) - before)).toBeLessThanOrEqual(1);
    await reload(page, half, text);
    await expect(page.locator(`${PANE} .folio-preview-notice`)).toBeHidden();
    expect(Math.abs((await top(page, first)) - before)).toBeLessThanOrEqual(1);
  });

  test('"Show more" opens by keyboard and shows the rest', async ({ page }) => {
    await openEditorPage(page);
    await open(page, nb([code('a', [prints(lines(300))])]));
    await expect(page.getByText('line 300')).toBeHidden();
    await page.locator(`${PANE} summary`).focus();
    await page.keyboard.press('Enter');
    await expect(page.getByText('line 300')).toBeVisible();
  });

  test('hostile outputs run nothing and load nothing', async ({ page }) => {
    const env = await openEditorPage(page);
    const loads: string[] = [];
    page.on('request', (r) => {
      if (r.url().includes('evil.test')) loads.push(r.url());
    });
    const run = 'window.__pwned=1';
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="9" height="9" onload="${run}"><script>${run}</script><image href="https://evil.test/a.png" width="9" height="9"/></svg>`;
    await open(page, nb([
      code('a', [
        shows({ 'application/javascript': run }),
        shows({ 'text/html': `<img src=x onerror="${run}"><script>${run}</script><iframe srcdoc="<script>parent.${run}</script>"></iframe><img src="https://evil.test/b.png">` }),
        shows({ 'image/svg+xml': svg }),
        shows({ 'text/markdown': `[x](javascript:${run}) <svg onload="${run}">` }),
      ]),
      md('![s](attachment:s.svg)', { attachments: { 's.svg': { 'image/svg+xml': svg } } }),
    ]));
    await page.locator(`${PANE} img[src^="data:image/svg"]`).evaluateAll((all) => Promise.all(all.map((i) => (i as HTMLImageElement).decode())));
    await expect(page.locator(`${PANE} :is(script, iframe, svg)`)).toHaveCount(0);
    await expect(page.locator(PANE)).toContainText('Left out: JavaScript');
    expect(await page.evaluate(() => (window as unknown as { __pwned?: number }).__pwned)).toBeUndefined();
    expect(loads).toEqual([]);
    expect(env.errors.filter((e) => !/Content.Security|net::ERR/i.test(e))).toEqual([]);
  });

  test('Split shows the JSON beside the cells', async ({ page }) => {
    await openEditorPage(page);
    await open(page, nb([md('# Beside')]), 'split');
    await expect(page.locator(`${PANE} h1`)).toHaveText('Beside');
    await expect(page.locator('.monaco-editor .view-lines').first()).toContainText('"cell_type"');
  });
});
