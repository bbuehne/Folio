/**
 * The colour of a printed page in Edge (folio-eat, ADR 0809).
 *
 * A document printed in the dark theme (print.theme "document", or an HTML export made in the dark) must be one colour
 * from edge to edge: the margins are painted like the page and the page colour reaches the bottom of every sheet. The
 * check is on the PDF Edge makes (the engine of WebView2's `PrintToPdf`, as in exportPrint.spec.ts): its content streams
 * name every filled rectangle, so the sheet fill (the largest) and the fill of the area inside the margins are read
 * without a PDF library or a rasterizer. Light printing must stay as it was: white paper, no dark fill anywhere.
 */
import { expect, test, type Browser, type Page } from '@playwright/test';
import { inflateSync } from 'node:zlib';
import type { DocOpenPayload, ExportHtmlResult, ThemeMode } from '../../src/bridge/protocol';
import { DEFAULT_HELLO, openEditorPage } from './harness';

const DOCUMENT = ['# Page colour', '', ...Array.from({ length: 90 }, (_, i) => `Paragraph ${String(i)}: the quick brown fox jumps over the lazy dog.\n`)].join('\n');
const MARGIN_MM = 20;

interface Fill {
  /** Red, green and blue as 0..255. */
  readonly rgb: readonly [number, number, number];
  readonly width: number;
  readonly height: number;
}

/** The filled rectangles of every page of `pdf`, in the order the page draws them (one array per page). */
function filledRectangles(pdf: Buffer): Fill[][] {
  const text = pdf.toString('latin1');
  const pages: Fill[][] = [];
  for (const match of text.matchAll(/stream\r?\n/g)) {
    const start = match.index + match[0].length;
    const end = text.indexOf('endstream', start);
    let content: string;
    try {
      content = inflateSync(pdf.subarray(start, end)).toString('latin1');
    } catch {
      continue; // fonts, images: not a content stream
    }

    const fills: Fill[] = [];
    for (const f of content.matchAll(/([\d.]+) ([\d.]+) ([\d.]+) rg\s+(?:\/\w+ gs\s+)?0 0 (\d+) (\d+) re\s+f\b/g)) {
      const [r, g, b] = [f[1], f[2], f[3]].map((v) => Math.round(Number(v) * 255));
      fills.push({ rgb: [r ?? 0, g ?? 0, b ?? 0], width: Number(f[4]), height: Number(f[5]) });
    }

    if (fills.length > 0) pages.push(fills);
  }

  return pages;
}

async function exportHtml(page: Page, theme: ThemeMode): Promise<string> {
  await openEditorPage(page, { hello: { ...DEFAULT_HELLO, theme: { mode: theme, accent: '#0078d4', reducedMotion: true } } });
  const open: DocOpenPayload = { docId: 'c1', displayName: 'page-colour.md', languageId: 'markdown', newLineEol: 'lf', content: DOCUMENT, version: 1, readOnly: false };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), open);
  const reply = await page.evaluate(() => window.__folioHost.request('export.html', { docId: 'c1' }));
  expect(reply.error).toBeUndefined();
  return (reply.payload as ExportHtmlResult).html;
}

async function printToPdf(browser: Browser, html: string): Promise<Fill[][]> {
  const context = await browser.newContext();
  try {
    const view = await context.newPage();
    await view.setContent(html, { waitUntil: 'load' });
    const margin = `${String(MARGIN_MM)}mm`;
    const pdf = await view.pdf({ format: 'Letter', margin: { top: margin, bottom: margin, left: margin, right: margin }, printBackground: true });
    return filledRectangles(pdf);
  } finally {
    await context.close();
  }
}

/** The sheet fill: the largest filled rectangle of a page. */
function sheetOf(fills: readonly Fill[]): Fill {
  return fills.reduce((a, b) => (b.width * b.height > a.width * a.height ? b : a));
}

test.describe('colour of the printed page', () => {
  test('dark: one colour edge to edge, margins and the bottom of every sheet included', async ({ page, browser }) => {
    test.setTimeout(120_000);
    const html = await exportHtml(page, 'dark');
    const pages = await printToPdf(browser, html);
    expect(pages.length).toBeGreaterThan(1);

    for (const fills of pages) {
      const sheet = sheetOf(fills);
      // The margin area: the sheet fill is the page colour (#1e1e1e), not the browser's darker dark canvas (#121212).
      expect(sheet.rgb).toEqual([30, 30, 30]);
      // Everything painted behind the text has that one colour.
      for (const fill of fills) expect(fill.rgb).toEqual([30, 30, 30]);
      // The page colour fills the area inside the margins down to the bottom margin (1 CSS px = 1/96 in, Letter = 1056 px).
      const inside = fills.filter((f) => f !== sheet).reduce((a, b) => Math.max(a, b.height), 0);
      const expected = 1056 - 2 * ((MARGIN_MM / 25.4) * 96);
      expect(Math.abs(inside - expected)).toBeLessThan(4);
    }
  });

  test('control: without the sheet rule the margins print darker than the page (the bug)', async ({ page, browser }) => {
    test.setTimeout(120_000);
    const html = await exportHtml(page, 'dark');
    const stripped = html.replace(/<style>\s*@page \{[^}]*\}\s*<\/style>/, '');
    expect(stripped).not.toBe(html);
    const [first] = await printToPdf(browser, stripped);
    expect(first).toBeDefined();
    expect(sheetOf(first ?? []).rgb).toEqual([18, 18, 18]);
  });

  test('light is unchanged: no sheet rule, no dark fill', async ({ page, browser }) => {
    test.setTimeout(120_000);
    const html = await exportHtml(page, 'light');
    expect(html).not.toContain('@page');
    for (const fills of await printToPdf(browser, html)) {
      for (const fill of fills) expect(fill.rgb).toEqual([255, 255, 255]);
    }
  });
});
