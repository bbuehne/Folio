/**
 * Vega and Vega-Lite charts in the built page, in Edge (folio-7aq.8; ADR 0300 to 0304): real rendering in light,
 * dark and high contrast, a theme switch, the inline error box, remote and file data refused with no request,
 * render-complete after the charts, several charts on one page, a runaway spec stopped by the time budget, and no
 * eval anywhere: the chart worker's script is served with a CSP that forbids `unsafe-eval` here.
 */
import { readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, RenderCompletedPayload } from '../../src/bridge/protocol';
import { BAR_VEGA, BAR_VEGA_LITE, LAYERED_VEGA_LITE, LINE_VEGA_LITE, SCATTER_VEGA_LITE, stringify } from '../unit/render/vegaSpecs';
import { APP_ORIGIN, openEditorPage, waitRendered } from './harness';
import { DOCUMENT_START } from './keys';

const ROOT = resolve(import.meta.dirname, '../../../..');
const fixture = (...parts: string[]): string => readFileSync(resolve(ROOT, 'fixtures', ...parts), 'utf8');
const DIST_ASSETS = resolve(import.meta.dirname, '../../dist/assets');

const fence = (language: string, spec: unknown): string => `\`\`\`${language}\n${typeof spec === 'string' ? spec : stringify(spec)}\n\`\`\`\n`;

async function open(page: Page, content: string, seq = 1, docId = 'd1', mode: 'rendered' | 'split' = 'rendered'): Promise<void> {
  const payload: DocOpenPayload = { docId, displayName: 'charts.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate(([d, m]) => window.__folioHost.emit('view.setMode', { docId: d, mode: m }), [docId, mode] as const);
  await waitRendered(page, seq);
}

async function completed(page: Page): Promise<RenderCompletedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('render.completed'))) as RenderCompletedPayload[];
}

type Mode = 'light' | 'dark' | 'highContrast' | 'highContrastLight';

async function setTheme(page: Page, mode: Mode): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
  await expect(page.locator('html')).toHaveAttribute('data-folio-theme', mode);
}

/**
 * Serves the chart worker script with `Content-Security-Policy: script-src 'self'` (no `unsafe-eval`), the way a
 * hardened host would, so that any use of `new Function` or `eval` in Vega fails here instead of passing silently.
 */
async function forbidEvalInChartWorker(page: Page): Promise<void> {
  const name = readdirSync(DIST_ASSETS).find((f) => /^vegaWorker-.*\.js$/.test(f));
  if (name === undefined) throw new Error('dist has no vegaWorker chunk; run the web build first.');
  const body = readFileSync(resolve(DIST_ASSETS, name));
  await page.route(`${APP_ORIGIN}/assets/${name}`, (route) =>
    route.fulfill({ status: 200, body, contentType: 'text/javascript', headers: { 'Content-Security-Policy': "script-src 'self'" } }),
  );
}

const charts = (page: Page) => page.locator('#folio-preview .folio-vega');
const textFill = (page: Page): Promise<string> => page.locator('#folio-preview .folio-vega svg text').first().evaluate((el) => getComputedStyle(el).fill);
const paneColour = (page: Page): Promise<string> => page.locator('#folio-preview').evaluate((el) => getComputedStyle(el).color);

test.describe('Vega and Vega-Lite charts', () => {
  test('Vega-Lite and Vega fences render real charts with their text, and render-complete waits for them', async ({ page }) => {
    const env = await openEditorPage(page);
    await forbidEvalInChartWorker(page);
    const doc = [
      '# Charts\n',
      fence('vega-lite', BAR_VEGA_LITE),
      fence('vega-lite', LINE_VEGA_LITE),
      fence('vega-lite', SCATTER_VEGA_LITE),
      fence('vega-lite', LAYERED_VEGA_LITE),
      fence('vega', BAR_VEGA),
      'The end.\n',
    ].join('\n');
    const started = Date.now();
    await open(page, doc);
    const firstRenderMs = Date.now() - started;
    await expect(charts(page)).toHaveCount(5);
    expect(await page.locator('#folio-preview [data-folio-block-state="pending"]').count()).toBe(0);
    await expect(page.locator('#folio-preview [data-folio-block-state="done"].folio-vega')).toHaveCount(5);
    for (const chart of await charts(page).all()) await expect(chart.locator(':scope > svg')).toBeVisible();
    // Axis titles, chart title and category labels are real text of the page.
    const first = charts(page).first();
    for (const label of ['Region', 'Sales (units)', 'Sales by region', 'North', 'West']) await expect(first.locator('svg text', { hasText: label }).first()).toBeVisible();
    await expect(page.locator('#folio-preview .folio-vega svg text', { hasText: 'Category' })).toBeVisible();
    // The spec text is kept but never shown.
    await expect(page.locator('#folio-preview .folio-vega > pre.folio-vega-source')).toHaveCount(5);
    await expect(page.locator('#folio-preview .folio-vega > pre.folio-vega-source').first()).toBeHidden();
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ version: 1, blockErrors: 0 }));
    // The Vega spec's link, tooltip and image mark did nothing: no anchor, no image, nothing requested.
    await expect(page.locator('#folio-preview .folio-vega a, #folio-preview .folio-vega image, #folio-preview .folio-vega title')).toHaveCount(0);
    console.log(`[charts] 5 charts first render (worker start, Vega and Vega-Lite chunk load, render, sanitize): ${String(firstRenderMs)} ms`);
    expect(env.blocked).toEqual([]);
    expect(env.served).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('charts follow light, dark and high contrast, and a theme switch redraws them (screenshots for a look)', async ({ page }, info) => {
    const env = await openEditorPage(page);
    await open(page, [fence('vega-lite', BAR_VEGA_LITE), fence('vega-lite', LINE_VEGA_LITE)].join('\n'));
    const pane = page.locator('#folio-preview');
    await expect(charts(page)).toHaveCount(2);
    await expect(charts(page).first()).toHaveAttribute('data-folio-vega-theme', 'light');
    const light = await textFill(page);
    expect(light).toBe(await paneColour(page));
    await pane.screenshot({ path: info.outputPath('charts-light.png') });
    await info.attach('charts-light', { path: info.outputPath('charts-light.png'), contentType: 'image/png' });

    const fills: Record<string, string> = { light };
    for (const mode of ['dark', 'highContrast', 'highContrastLight'] as const) {
      await setTheme(page, mode);
      await expect(charts(page).first()).toHaveAttribute('data-folio-vega-theme', mode);
      await expect(charts(page).nth(1)).toHaveAttribute('data-folio-vega-theme', mode);
      fills[mode] = await textFill(page);
      expect(fills[mode]).toBe(await paneColour(page));
      await pane.screenshot({ path: info.outputPath(`charts-${mode}.png`) });
      await info.attach(`charts-${mode}`, { path: info.outputPath(`charts-${mode}.png`), contentType: 'image/png' });
    }

    expect(new Set(Object.values(fills)).size).toBe(4);
    // One chart per block, still: the old drawing was replaced, not added to.
    await expect(page.locator('#folio-preview .folio-vega > svg')).toHaveCount(2);
    await setTheme(page, 'light');
    await expect(charts(page).first()).toHaveAttribute('data-folio-vega-theme', 'light');
    expect(await textFill(page)).toBe(light);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('the first theme is the one the page already has (a dark page renders dark charts at once)', async ({ page }) => {
    await openEditorPage(page);
    await setTheme(page, 'dark');
    await open(page, fence('vega-lite', BAR_VEGA_LITE));
    await expect(charts(page).first()).toHaveAttribute('data-folio-vega-theme', 'dark');
    expect(await textFill(page)).toBe(await paneColour(page));
  });

  test('several charts on one page keep their own clip paths and gradients', async ({ page }) => {
    await openEditorPage(page);
    await open(page, [fence('vega', BAR_VEGA), fence('vega', BAR_VEGA), fence('vega-lite', BAR_VEGA_LITE)].join('\n'));
    await expect(charts(page)).toHaveCount(3);
    const result = await page.evaluate(() => {
      const ids = [...document.querySelectorAll('#folio-preview .folio-vega [id]')].map((e) => e.id);
      const dangling: string[] = [];
      for (const chart of document.querySelectorAll('#folio-preview .folio-vega')) {
        const own = new Set([...chart.querySelectorAll('[id]')].map((e) => e.id));
        for (const el of chart.querySelectorAll('*')) {
          for (const name of ['clip-path', 'fill', 'stroke']) {
            const m = /^url\(#(.+)\)$/.exec(el.getAttribute(name) ?? '');
            if (m !== null && !own.has(m[1] ?? '')) dangling.push(`${name}=${el.getAttribute(name) ?? ''}`);
          }
        }
      }
      return { ids: ids.length, unique: new Set(ids).size, dangling };
    });
    expect(result.ids).toBeGreaterThan(3);
    expect(result.unique).toBe(result.ids);
    expect(result.dangling).toEqual([]);
  });

  test('invalid specs are inline error boxes; the valid chart next to them still renders; blockErrors counts them', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('broken', 'vega-invalid.md'));
    const boxes = page.locator('#folio-preview .folio-vega.folio-block-error');
    await expect(boxes).toHaveCount(2);
    await expect(boxes.first()).toContainText('Vega error');
    await expect(boxes.first()).toContainText('not valid JSON');
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 2 }));
    await expect(page.locator('#folio-preview svg')).toHaveCount(0);

    await open(page, fixture('broken', 'vega-lite-invalid.md'), 2, 'd2');
    await expect(page.locator('#folio-preview .folio-vega.folio-block-error')).toHaveCount(3);
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 3 }));

    await open(page, fixture('broken', 'mixed-valid-and-broken.md'), 3, 'd3');
    await expect(page.locator('#folio-preview .folio-vega')).toHaveCount(2);
    await expect(page.locator('#folio-preview .folio-vega[data-folio-block-state="done"] svg')).toHaveCount(1);
    await expect(page.locator('#folio-preview .folio-vega.folio-block-error')).toHaveCount(1);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('remote and file data, remote images and links are refused and no request is made', async ({ page }) => {
    const env = await openEditorPage(page);
    const requested: string[] = [];
    page.on('request', (r) => requested.push(r.url()));
    page.on('worker', (w) => requested.push(`worker:${w.url()}`));
    const doc = [
      fence('vega-lite', { data: { url: 'https://evil.example/data.json' }, mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' } } }),
      fence('vega', { width: 10, height: 10, data: [{ name: 'd', url: 'http://127.0.0.1:9/data.csv', format: { type: 'csv' } }], marks: [] }),
      fence('vega', { width: 10, height: 10, data: [{ name: 'd', url: 'file:///C:/Windows/win.ini', format: { type: 'csv' } }], marks: [] }),
      fence('vega', { width: 10, height: 10, data: [{ name: 'd', url: 'data/cars.csv', format: { type: 'csv' } }], marks: [] }),
      fence('vega', BAR_VEGA), // an image mark with a remote URL, an href encoding and a tooltip: renders, requests nothing
      fixture('markdown', 'vega-lite.md'),
    ].join('\n');
    await open(page, doc);
    await expect(page.locator('#folio-preview .folio-vega.folio-block-error')).toHaveCount(4 + 2);
    await expect(page.locator('#folio-preview .folio-vega.folio-block-error').first()).toContainText('cannot load data');
    await expect(page.locator('#folio-preview .folio-vega[data-folio-block-state="done"]')).toHaveCount(2); // BAR_VEGA and the fixture's inline chart
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 6 }));
    // Hovering and clicking everything in the charts does nothing.
    for (const el of await page.locator('#folio-preview .folio-vega svg rect').all()) {
      await el.hover({ force: true }).catch(() => undefined);
      await el.click({ force: true }).catch(() => undefined);
    }

    expect(env.blocked).toEqual([]); // nothing outside the app origin was even attempted
    expect(env.served).toEqual([]);
    expect(requested.filter((u) => !u.startsWith(APP_ORIGIN) && !u.startsWith('worker:') && !u.startsWith('blob:') && !u.startsWith('data:'))).toEqual([]);
    expect(page.frames()).toHaveLength(1);
  });

  test('data files next to the document come from the host (content.readData); ../ and other schemes never reach it', async ({ page }) => {
    const env = await openEditorPage(page, { answers: { 'content.readData': { result: { text: fixture('markdown', 'data', 'cars.csv') } } } });
    const requested: string[] = [];
    page.on('request', (r) => requested.push(r.url()));
    const scatter = (url: string): unknown => ({
      width: 120,
      height: 80,
      data: { url },
      mark: 'point',
      encoding: { x: { field: 'Horsepower', type: 'quantitative' }, y: { field: 'Miles_per_Gallon', type: 'quantitative' } },
    });
    const doc = [
      fence('vega-lite', scatter('data/cars.csv')),
      fence('vega', { width: 50, height: 50, data: [{ name: 'd', url: 'data/cars.csv', format: { type: 'csv' } }], marks: [{ type: 'text', from: { data: 'd' }, encode: { enter: { text: { field: 'Name' } } } }] }),
      fence('vega-lite', scatter('../secret.csv')),
      fence('vega-lite', scatter('%2e%2e/secret.csv')),
      fence('vega-lite', scatter('https://evil.example/data.csv')),
      fence('vega-lite', scatter('javascript:alert(1)')),
    ].join('\n');
    const payload: DocOpenPayload = {
      docId: 'd1', displayName: 'charts.md', languageId: 'markdown', newLineEol: 'lf', content: doc, version: 1, readOnly: false,
      contentPolicy: { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false },
    };
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
    await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview .folio-vega[data-folio-block-state="done"] svg')).toHaveCount(2);
    await expect(page.locator('#folio-preview .folio-vega').nth(1).locator('svg text', { hasText: 'buick skylark 320' })).toHaveCount(1);
    const errors = page.locator('#folio-preview .folio-vega.folio-block-error');
    await expect(errors).toHaveCount(4);
    await expect(errors.nth(0)).toContainText("cannot load data from ../secret.csv: the file is outside the document's folder");
    await expect(errors.nth(2)).toContainText('remote content is blocked for this document');
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 4 }));
    const asked = await page.evaluate(() => window.__folioHost.received.filter((m) => m.kind === 'request' && m.type === 'content.readData').map((m) => m.payload));
    // Each of the two charts asked for its data once; nothing refused reached the host.
    expect(asked).toEqual([
      { docId: 'd1', url: 'data/cars.csv' },
      { docId: 'd1', url: 'data/cars.csv' },
    ]);
    expect(env.blocked).toEqual([]);
    expect(env.served).toEqual([]);
    expect(requested.filter((u) => !u.startsWith(APP_ORIGIN) && !u.startsWith('blob:') && !u.startsWith('data:'))).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  /** Horizontal bars, one row of 40 px for each line of the file: more lines make the chart taller. */
  const rows = (url: string): unknown => ({ data: { url }, mark: 'bar', height: { step: 40 }, encoding: { y: { field: 'name', type: 'nominal' }, x: { field: 'n', type: 'quantitative' } } });
  const csv = (...names: string[]): string => `name,n\n${names.map((n, i) => `${n},${String(i + 1)}\n`).join('')}`;
  const FOLDER = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };

  async function openWithData(page: Page, content: string, contentPolicy: DocOpenPayload['contentPolicy'] = FOLDER): Promise<void> {
    const payload: DocOpenPayload = { docId: 'd1', displayName: 'charts.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false, contentPolicy };
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
    await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
    await waitRendered(page, 1);
  }

  const write = (page: Page, url: string, text: string | null): Promise<void> =>
    page.evaluate(
      async ([u, t]) => {
        window.__folioHost.writeData(u, t);
        await window.__folioHost.emit('content.dataChanged', { docId: 'd1', urls: [u] });
      },
      [url, text] as const,
    );
  const reads = (page: Page): Promise<string[]> =>
    page.evaluate(() => window.__folioHost.received.filter((m) => m.kind === 'request' && m.type === 'content.readData').map((m) => (m.payload as { url: string }).url));

  test('a changed data file draws only the charts that use it again, and the reader stays where they are (folio-dw5)', async ({ page }) => {
    const env = await openEditorPage(page, { dataFiles: { 'a.csv': csv('ant', 'bee'), 'b.csv': csv('cat') } });
    const filler = Array.from({ length: 60 }, (_, i) => `Paragraph ${String(i)}\n`).join('\n');
    await openWithData(page, [fence('vega-lite', rows('a.csv')), fence('vega-lite', rows('b.csv')), fence('vega-lite', BAR_VEGA_LITE), filler].join('\n'));
    await expect(charts(page).locator('> svg')).toHaveCount(3);
    expect(await page.evaluate(() => window.__folioHost.events('content.dataFiles'))).toEqual([{ docId: 'd1', urls: ['a.csv', 'b.csv'] }]);
    const renders = (await completed(page)).length;
    await charts(page).locator('> svg').evaluateAll((els) => {
      for (const el of els) el.setAttribute('data-test-marker', '1');
    });
    // Edge's own scroll anchoring would hide a page that does not keep the place itself; other web views have none.
    await page.addStyleTag({ content: '#folio-preview, #folio-preview * { overflow-anchor: none !important; }' });
    const place = page.locator('#folio-preview p', { hasText: 'Paragraph 30' });
    await place.evaluate((el) => {
      el.scrollIntoView({ block: 'start' });
    });
    const top = (): Promise<number> => place.evaluate((el) => el.getBoundingClientRect().top);
    const height = (): Promise<number> => charts(page).first().evaluate((el) => el.getBoundingClientRect().height);
    const [topBefore, heightBefore] = [await top(), await height()];
    await page.evaluate(() => {
      window.__folioHost.clear();
    });

    await write(page, 'a.csv', csv('ant', 'bee', 'dog', 'eel', 'fox'));
    await expect(charts(page).first().locator('svg text', { hasText: 'fox' })).toHaveCount(1);
    await waitRendered(page, 1);
    expect(await height()).toBeGreaterThan(heightBefore + 100); // the chart above grew
    expect(Math.abs((await top()) - topBefore)).toBeLessThanOrEqual(1);
    expect(await charts(page).locator('> svg').evaluateAll((els) => els.map((el) => el.getAttribute('data-test-marker')))).toEqual([null, '1', '1']);
    expect(await reads(page)).toEqual(['a.csv']);
    expect(await completed(page)).toHaveLength(0);
    expect(renders).toBeGreaterThan(0);
    expect(env.errors).toEqual([]);
  });

  test('a half-written data file never shows as an error; a deleted one does, and its chart comes back with it (folio-dw5)', async ({ page }) => {
    await openEditorPage(page, { dataFiles: { 'a.json': '[{"name":"ant","n":1}]' } });
    await openWithData(page, fence('vega-lite', rows('a.json')));
    const chart = charts(page).first();
    await expect(chart.locator('svg text', { hasText: 'ant' })).toHaveCount(1);
    await chart.evaluate((el) => {
      new MutationObserver(() => {
        if (el.classList.contains('folio-block-error')) document.body.setAttribute('data-test-error-seen', '1');
      }).observe(el, { attributes: true, childList: true });
    });

    await write(page, 'a.json', '[{"name":"bee","n":1},{"na');
    await expect.poll(async () => (await reads(page)).length).toBe(2); // read, and not parsed
    await page.evaluate(() => {
      window.__folioHost.writeData('a.json', '[{"name":"bee","n":1}]'); // finished; the page is not told
    });
    await expect(chart.locator('svg text', { hasText: 'bee' })).toHaveCount(1);
    await expect(page.locator('body')).not.toHaveAttribute('data-test-error-seen', '1');

    await write(page, 'a.json', null);
    await expect(chart).toHaveClass(/folio-block-error/);
    await expect(chart).toContainText('a.json');
    await write(page, 'a.json', '[{"name":"cat","n":1}]');
    await expect(chart.locator('svg text', { hasText: 'cat' })).toHaveCount(1);
    await expect(chart).not.toHaveClass(/folio-block-error/);
  });

  test('saving an untitled document, and Load remote content, draw the charts that were error boxes (folio-azv)', async ({ page }) => {
    await openEditorPage(page, { dataFiles: { 'a.csv': csv('ant'), 'https://data.example.test/x.csv': csv('far') } });
    await openWithData(page, [fence('vega-lite', rows('a.csv')), fence('vega-lite', rows('https://data.example.test/x.csv')), fence('vega-lite', BAR_VEGA_LITE)].join('\n'), { remoteAllowed: false });
    await expect(page.locator('#folio-preview .folio-vega.folio-block-error')).toHaveCount(2);
    await charts(page).nth(2).locator('> svg').evaluate((el) => {
      el.setAttribute('data-test-marker', '1');
    });

    await page.evaluate((policy) => window.__folioHost.emit('content.policy', { docId: 'd1', policy }), FOLDER);
    await expect(charts(page).first().locator('svg text', { hasText: 'ant' })).toHaveCount(1);
    await expect(charts(page).nth(1)).toContainText('remote content is blocked for this document');
    await expect(page.locator('.folio-remote-bar')).toContainText('data of 1 chart'); // folio-s58
    await page.evaluate((policy) => window.__folioHost.emit('content.policy', { docId: 'd1', policy: { ...policy, remoteAllowed: true } }), FOLDER);
    await expect(charts(page).nth(1).locator('svg text', { hasText: 'far' })).toHaveCount(1);
    await expect(page.locator('.folio-remote-bar')).toBeHidden();
    await waitRendered(page, 1);
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 0 }));
    await expect(charts(page).nth(2).locator('> svg')).toHaveAttribute('data-test-marker', '1');
  });

  test('remote chart data is asked of the host only when the document allows remote content', async ({ page }) => {
    await openEditorPage(page, { answers: { 'content.readData': { result: { text: 'a,b\n1,2\n3,4\n' } } } });
    const spec = { data: { url: 'https://data.example.test/x.csv' }, mark: 'point', encoding: { x: { field: 'a', type: 'quantitative' }, y: { field: 'b', type: 'quantitative' } } };
    const payload: DocOpenPayload = {
      docId: 'd1', displayName: 'charts.md', languageId: 'markdown', newLineEol: 'lf', content: fence('vega-lite', spec), version: 1, readOnly: false,
      contentPolicy: { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: true },
    };
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
    await page.evaluate(() => window.__folioHost.emit('view.setMode', { docId: 'd1', mode: 'rendered' }));
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview .folio-vega[data-folio-block-state="done"] svg')).toHaveCount(1);
    const asked = await page.evaluate(() => window.__folioHost.received.filter((m) => m.kind === 'request' && m.type === 'content.readData').map((m) => m.payload));
    expect(asked).toEqual([{ docId: 'd1', url: 'https://data.example.test/x.csv' }]);
  });

  test('a runaway spec is stopped by the time budget, becomes an error box, and the next chart still renders', async ({ page }) => {
    test.setTimeout(90_000);
    const env = await openEditorPage(page);
    // A catastrophic regular expression: synchronous CPU work that only terminating the worker can stop. For many rows, because
    // WebKit gives up on each one after about half a second.
    const runaway = {
      width: 10, height: 10, marks: [],
      data: [{ name: 'd', transform: [{ type: 'sequence', start: 0, stop: 1000 }, { type: 'formula', as: 'x', expr: "test(regexp('(a+)+$'), 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!' + datum.data)" }] }],
    };
    const started = Date.now();
    await open(page, [fence('vega', runaway), '\ntext\n'].join('\n'));
    const elapsed = Date.now() - started;
    await expect(page.locator('#folio-preview .folio-vega.folio-block-error')).toHaveCount(1);
    await expect(page.locator('#folio-preview .folio-vega.folio-block-error')).toContainText(/stopped|did not finish|failed/);
    console.log(`[charts] runaway spec became an error box after ${String(elapsed)} ms`);
    expect(elapsed).toBeLessThan(15_000);
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 1 }));
    // The worker was replaced: the next chart renders.
    await open(page, fence('vega-lite', BAR_VEGA_LITE), 2, 'd2');
    await expect(page.locator('#folio-preview .folio-vega[data-folio-block-state="done"] svg')).toHaveCount(1);
    expect(env.blocked).toEqual([]);
  });

  test('an edit elsewhere does not redraw a chart (its element is kept)', async ({ page }) => {
    await openEditorPage(page);
    await open(page, `# A\n\n${fence('vega-lite', BAR_VEGA_LITE)}\n${fence('vega-lite', LINE_VEGA_LITE)}`, 1, 'd1', 'split');
    await expect(page.locator('#folio-preview .folio-vega svg')).toHaveCount(2);
    await charts(page).evaluateAll((els) => {
      for (const el of els) el.setAttribute('data-test-marker', '1');
    });
    await page.locator('#folio-editor').click({ position: { x: 120, y: 12 } });
    await page.keyboard.press(DOCUMENT_START);
    await page.keyboard.press('End');
    await page.keyboard.type('Z');
    await waitRendered(page, 1);
    await expect(page.locator('#folio-preview h1')).toContainText('AZ');
    await expect(charts(page).first()).toHaveAttribute('data-test-marker', '1');
    await expect(charts(page).nth(1)).toHaveAttribute('data-test-marker', '1');
    await expect(page.locator('#folio-preview .folio-vega > svg')).toHaveCount(2);
  });

  test('the app page CSP is unchanged (no unsafe-eval) and no chart code needed it', async ({ page }) => {
    await page.addInitScript(() => {
      const seen: string[] = [];
      Reflect.set(window, '__cspViolations', seen);
      document.addEventListener('securitypolicyviolation', (e) => seen.push(`${e.violatedDirective} ${e.blockedURI}`));
    });
    const env = await openEditorPage(page);
    await forbidEvalInChartWorker(page);
    const csp = await page.locator('meta[http-equiv="Content-Security-Policy"]').getAttribute('content');
    expect(csp).toContain("script-src 'self';");
    expect(csp).not.toContain('unsafe-eval');
    expect(csp).not.toContain('wasm-unsafe-eval');
    await open(page, [fence('vega-lite', { data: { values: [{ a: 1 }, { a: 2 }] }, transform: [{ calculate: 'datum.a * 10', as: 'b' }, { filter: 'datum.b > 10' }], mark: 'bar', encoding: { x: { field: 'a', type: 'ordinal' }, y: { field: 'b', type: 'quantitative' } } }), fence('vega', BAR_VEGA)].join('\n'));
    await expect(page.locator('#folio-preview .folio-vega[data-folio-block-state="done"] svg')).toHaveCount(2);
    const violations = await page.evaluate(() => (Reflect.get(window, '__cspViolations') as string[] | undefined) ?? []);
    expect(violations).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('the voronoi transform draws its cells (d3-delaunay shipped, owner accepted the Unlicense; folio-7aq.22, ADR 0306)', async ({ page }) => {
    const env = await openEditorPage(page);
    await forbidEvalInChartWorker(page);
    const spec = {
      width: 120,
      height: 120,
      data: [{ name: 'p', values: [{ x: 10, y: 10 }, { x: 100, y: 30 }, { x: 50, y: 110 }, { x: 60, y: 60 }] }],
      marks: [
        { type: 'symbol', name: 'pts', from: { data: 'p' }, encode: { enter: { x: { field: 'x' }, y: { field: 'y' } } } },
        {
          type: 'path',
          from: { data: 'pts' },
          encode: { enter: { stroke: { value: '#888888' }, fill: { value: 'transparent' } } },
          transform: [{ type: 'voronoi', x: 'datum.x', y: 'datum.y', size: [120, 120] }],
        },
      ],
    };
    await open(page, `# Voronoi\n\n${fence('vega', spec)}`);
    await expect(charts(page)).toHaveCount(1);
    await expect(page.locator('#folio-preview .folio-block-error')).toHaveCount(0);
    const cells = await page
      .locator('#folio-preview .folio-vega svg .mark-path path')
      .evaluateAll((paths) => paths.map((p) => p.getAttribute('d') ?? ''));
    expect(cells).toHaveLength(4);
    for (const d of cells) expect(d).toMatch(/^M[\d.,\- ]+(?:L[\d.,\- ]+)+Z$/);
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ version: 1, blockErrors: 0 }));
    expect(env.errors).toEqual([]);
  });
});
