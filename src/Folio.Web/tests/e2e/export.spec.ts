/**
 * Self-contained HTML export in Edge (folio-u6y.2, ADR 0600 to 0602).
 *
 * 1. The built page answers `export.html` for a document left in Raw mode (the preview was never shown), with real
 *    KaTeX, Shiki, Mermaid, Vega and map rendering.
 * 2. The test does the host's part, which in the app is `Folio.Core.Export.HtmlExportImages` (covered by
 *    `HtmlExportImagesTests`): each image token becomes a `data:` URL of the file's bytes.
 * 3. The file is read back from disk into a fresh browser context that is offline and aborts every request: images decode,
 *    math is drawn with the embedded KaTeX fonts (their faces report `loaded`, which an offline `https:` font could not),
 *    the diagram, chart and map are inline SVG, there is no script, and not one request leaves the file.
 */
import { readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ExportHtmlResult } from '../../src/bridge/protocol';
import { openEditorPage, type HostMessage } from './harness';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures');
const PNG = readFileSync(resolve(FIXTURES, 'markdown/images/sample.png'));
const FOLDER = 'https://doc-0123456789abcdef.folio.invalid/';

const VEGA_LITE = JSON.stringify({
  data: { values: [{ a: 'A', b: 28 }, { a: 'B', b: 55 }, { a: 'C', b: 43 }] },
  mark: 'bar',
  encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' } },
});
const GEOJSON = JSON.stringify({ type: 'Feature', properties: {}, geometry: { type: 'Polygon', coordinates: [[[0, 0], [10, 0], [10, 10], [0, 10], [0, 0]]] } });

const DOCUMENT = [
  '# Export check',
  '',
  'Euler: $e^{i\\pi} + 1 = 0$.',
  '',
  '$$',
  '\\int_0^1 x^2\\,dx = \\frac{1}{3}',
  '$$',
  '',
  '![sample](images/sample.png) ![remote](https://images.example.test/remote.png)',
  '',
  '```mermaid',
  'flowchart LR',
  '  Start --> Finish',
  '```',
  '',
  '```vega-lite',
  VEGA_LITE,
  '```',
  '',
  '```geojson',
  GEOJSON,
  '```',
  '',
  '```ts',
  'const answer: number = 42;',
  '```',
  '',
].join('\n');

async function exportOpenDocument(page: Page): Promise<ExportHtmlResult> {
  const payload: DocOpenPayload = {
    docId: 'd1', displayName: 'export-check.md', languageId: 'markdown', newLineEol: 'lf', content: DOCUMENT, version: 3, readOnly: false,
    contentPolicy: { resourceBase: FOLDER, remoteAllowed: false },
  };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  const reply: HostMessage = await page.evaluate(() => window.__folioHost.request('export.html', { docId: 'd1' }));
  expect(reply.error).toBeUndefined();
  return reply.payload as ExportHtmlResult;
}

/** The host's step (HtmlExportImages in Core): every token becomes a data: URL of the image the URL names. */
function embedImages(result: ExportHtmlResult): string {
  let html = result.html;
  for (const image of result.images) {
    expect(image.url).toBe(`${FOLDER}images/sample.png`);
    html = html.replace(`src="${image.token}"`, `src="data:image/png;base64,${PNG.toString('base64')}"`);
  }

  return html;
}

test.describe('export to self-contained HTML', () => {
  test('a Raw-mode document exports to a file that renders completely with the network off', async ({ page, browser }, testInfo) => {
    test.setTimeout(90_000);
    const env = await openEditorPage(page, { serve: (url) => (url.href === `${FOLDER}images/sample.png` ? { body: PNG, contentType: 'image/png' } : undefined) });
    const result = await exportOpenDocument(page);

    // The page itself loaded nothing for the export but its own fonts, and the preview pane was never used.
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
    expect(await page.locator('#folio-preview .folio-markdown > *').count()).toBe(0);
    expect(await page.locator('.folio-export-stage').count()).toBe(0);
    expect(result.version).toBe(3);
    expect(result.blockErrors).toBe(0);
    expect(result.images).toHaveLength(1);
    expect(result.html).not.toMatch(/<script/i);

    const file = testInfo.outputPath('export-check.html');
    writeFileSync(file, embedImages(result), 'utf8');

    const context = await browser.newContext();
    try {
      await context.setOffline(true);
      const requests: string[] = [];
      await context.route('**/*', async (route) => {
        requests.push(route.request().url());
        await route.abort('internetdisconnected');
      });
      const view = await context.newPage();
      const problems: string[] = [];
      view.on('console', (m) => {
        if (m.type() === 'error' || m.type() === 'warning') problems.push(m.text());
      });
      view.on('pageerror', (e) => problems.push(e.message));
      view.on('requestfailed', (r) => problems.push(`failed: ${r.url()}`));
      // A file: navigation counts as network in Chromium's offline mode, so the bytes written above are read back from
      // disk and loaded into the blank page; the document still parses its own CSP meta, styles and data: URLs.
      await view.setContent(readFileSync(file, 'utf8'), { waitUntil: 'load' });
      await view.evaluate(() => document.fonts.ready);

      // No script of any kind, and the file's own CSP.
      expect(await view.locator('script').count()).toBe(0);
      expect(await view.locator('meta[http-equiv="Content-Security-Policy"]').getAttribute('content')).toContain("default-src 'none'");
      expect(await view.locator('html').getAttribute('data-folio-theme')).toBe('light');

      // The local image decodes from its data: URL; the blocked remote one is the alt-text box with no source.
      const sample = view.locator('img[alt="sample"]');
      expect(await sample.evaluate((img: HTMLImageElement) => img.src.startsWith('data:image/png;base64,'))).toBe(true);
      await expect.poll(() => sample.evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth === 64 && img.naturalHeight === 64)).toBe(true);
      expect(await view.locator('img[alt="remote"]').getAttribute('src')).toBeNull();
      expect(await view.locator('img[alt="remote"]').getAttribute('class')).toContain('folio-blocked-image');

      // Math: KaTeX markup, laid out in KaTeX_Main, whose embedded faces loaded (offline, so only from data:).
      expect(await view.locator('.katex').count()).toBeGreaterThanOrEqual(2);
      expect(await view.locator('.katex-display').count()).toBe(1);
      const fonts = await view.evaluate(async () => {
        await document.fonts.ready;
        const faces = [...document.fonts].map((f) => ({ family: f.family.replace(/["']/g, ''), status: f.status }));
        const main = document.querySelector('.katex .mathnormal');
        return {
          mainLoaded: faces.some((f) => f.family === 'KaTeX_Main' && f.status === 'loaded'),
          mathLoaded: faces.some((f) => f.family === 'KaTeX_Math' && f.status === 'loaded'),
          failed: faces.filter((f) => f.status === 'error').map((f) => f.family),
          mathFamily: main === null ? '' : getComputedStyle(main).fontFamily,
        };
      });
      expect(fonts.failed).toEqual([]);
      expect(fonts.mainLoaded).toBe(true);
      expect(fonts.mathLoaded).toBe(true);
      expect(fonts.mathFamily).toContain('KaTeX_Math');

      // Diagram, chart and map are inline SVG with their drawing in it.
      const diagram = view.locator('.folio-mermaid .folio-mermaid-diagram svg');
      await expect(diagram).toHaveCount(1);
      await expect(diagram.locator('text, foreignObject').filter({ hasText: 'Finish' }).first()).toBeAttached();
      expect(await view.locator('.folio-mermaid pre.folio-mermaid-source').count()).toBe(0);
      const chart = view.locator('.folio-vega > svg');
      await expect(chart).toHaveCount(1);
      expect(await chart.locator('path[aria-roledescription="bar"]').count()).toBe(3);
      expect(await view.locator('.folio-map svg path').count()).toBeGreaterThan(0);
      expect((await diagram.boundingBox())?.width ?? 0).toBeGreaterThan(50);
      expect((await chart.boundingBox())?.height ?? 0).toBeGreaterThan(50);

      // Code keeps its highlighting colours (the light theme's custom properties) and has no toolbar.
      const keyword = view.locator('.folio-code span[style]', { hasText: 'const' }).first();
      expect(await keyword.evaluate((el) => getComputedStyle(el).color)).not.toBe(await view.locator('.folio-code code').evaluate((el) => getComputedStyle(el).color));
      expect(await view.locator('.folio-code-tools').count()).toBe(0);

      // Nothing tried to leave the file, and nothing complained (a CSP violation would be a console error).
      expect(requests).toEqual([]);
      expect(problems).toEqual([]);
    } finally {
      await context.close();
    }
  });

  test('export.html is refused for a document that is not Markdown and for one the page does not have', async ({ page }) => {
    await openEditorPage(page);
    const payload: DocOpenPayload = { docId: 'c1', displayName: 'data.csv', languageId: 'csv', newLineEol: 'lf', content: 'a,b\n1,2\n', version: 1, readOnly: false };
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
    const csv: HostMessage = await page.evaluate(() => window.__folioHost.request('export.html', { docId: 'c1' }));
    expect(csv.error?.code).toBe('forbidden');
    const other: HostMessage = await page.evaluate(() => window.__folioHost.request('export.html', { docId: 'nope' }));
    expect(other.error?.code).toBe('not_found');
  });
});
