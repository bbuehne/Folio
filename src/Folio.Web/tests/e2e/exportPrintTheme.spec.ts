/**
 * The light print theme in Edge (folio-pq3, ADR 0614): `export.html` with `theme: "light"` on a page that shows the dark
 * theme gives a light document whose diagrams and charts are drawn in the light theme (not recoloured text), equal in colour
 * to an export made while the page is light, and different from the dark export. The page keeps showing the dark theme.
 */
import { expect, test, type Browser, type Page } from '@playwright/test';
import type { DocOpenPayload, ExportHtmlPayload, ExportHtmlResult, ThemeMode } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage, type HostMessage } from './harness';

const VEGA_LITE = JSON.stringify({
  data: { values: [{ a: 'A', b: 28 }, { a: 'B', b: 55 }, { a: 'C', b: 43 }] },
  mark: 'bar',
  encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' } },
});

const DOCUMENT = ['# Theme check', '', 'Some text.', '', '```mermaid', 'flowchart LR', '  Start --> Finish', '```', '', '```vega-lite', VEGA_LITE, '```', ''].join('\n');

async function exportAs(page: Page, theme?: ThemeMode): Promise<string> {
  const payload: ExportHtmlPayload = theme === undefined ? { docId: 't1' } : { docId: 't1', theme };
  const reply: HostMessage = await page.evaluate((p) => window.__folioHost.request('export.html', p), payload);
  expect(reply.error).toBeUndefined();
  const result = reply.payload as ExportHtmlResult;
  expect(result.blockErrors).toBe(0);
  return result.html;
}

interface Look {
  theme: string | null;
  scheme: string | null;
  background: string;
  text: string;
  /** Computed fill and stroke colours used inside the diagram and the chart (sorted, distinct). */
  diagram: string[];
  chart: string[];
}

async function look(browser: Browser, html: string): Promise<Look> {
  const context = await browser.newContext();
  try {
    const view = await context.newPage();
    await view.setContent(html, { waitUntil: 'load' });
    return await view.evaluate(() => {
      const colours = (selector: string): string[] => {
        const root = document.querySelector(selector);
        if (root === null) throw new Error(`no ${selector}`);
        const seen = new Set<string>();
        for (const el of [root, ...root.querySelectorAll('*')]) {
          const style = getComputedStyle(el);
          for (const value of [style.fill, style.stroke]) if (value !== 'none' && value !== '') seen.add(value);
        }

        return [...seen].sort();
      };
      return {
        theme: document.documentElement.getAttribute('data-folio-theme'),
        scheme: document.querySelector('meta[name="color-scheme"]')?.getAttribute('content') ?? null,
        background: getComputedStyle(document.body).backgroundColor,
        text: getComputedStyle(document.querySelector('article p') ?? document.body).color,
        diagram: colours('.folio-mermaid .folio-mermaid-diagram svg'),
        chart: colours('.folio-vega > svg'),
      };
    });
  } finally {
    await context.close();
  }
}

test.describe('export.html theme', () => {
  test('a dark page exports a light document whose diagrams and charts are drawn light, and keeps showing dark', async ({ page, browser }) => {
    test.setTimeout(120_000);
    const env = await openEditorPage(page, { hello: { ...DEFAULT_HELLO, theme: { mode: 'dark', accent: '#0078d4', reducedMotion: true } } });
    const open: DocOpenPayload = { docId: 't1', displayName: 'theme-check.md', languageId: 'markdown', newLineEol: 'lf', content: DOCUMENT, version: 1, readOnly: false };
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), open);
    expect(await page.evaluate(() => document.documentElement.getAttribute('data-folio-theme'))).toBe('dark');

    const lightFromDark = await exportAs(page, 'light');
    const dark = await exportAs(page);
    // The page still shows dark and the stage is gone: asking for another theme changed nothing on screen.
    expect(await page.evaluate(() => document.documentElement.getAttribute('data-folio-theme'))).toBe('dark');
    expect(await page.locator('.folio-export-stage').count()).toBe(0);

    await page.evaluate(() => window.__folioHost.emit('theme.changed', { mode: 'light', accent: '#0078d4', reducedMotion: true }));
    await expect.poll(() => page.evaluate(() => document.documentElement.getAttribute('data-folio-theme'))).toBe('light');
    const light = await exportAs(page);
    expect(env.errors).toEqual([]);

    const a = await look(browser, lightFromDark);
    const b = await look(browser, dark);
    const c = await look(browser, light);

    expect(a.theme).toBe('light');
    expect(a.scheme).toBe('light');
    expect(a.background).toBe('rgb(255, 255, 255)');
    expect(a.text).toBe(c.text);
    expect(b.theme).toBe('dark');
    expect(b.background).toBe('rgb(30, 30, 30)');
    expect(b.text).not.toBe(a.text);

    // Drawn for the theme: the light export's diagram and chart use exactly the colours of an export made in the light
    // theme, and not those of the dark one.
    expect(a.diagram.length).toBeGreaterThan(1);
    expect(a.chart.length).toBeGreaterThan(1);
    expect(a.diagram).toEqual(c.diagram);
    expect(a.chart).toEqual(c.chart);
    expect(a.diagram).not.toEqual(b.diagram);
    expect(a.chart).not.toEqual(b.chart);
  });
});
