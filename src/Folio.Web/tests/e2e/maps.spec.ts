/**
 * GeoJSON and TopoJSON maps in the built page, in Edge (folio-7aq.9; ADR 0330 to 0333): the fixtures' shapes drawn
 * as SVG, render.completed only after the maps, lazy loading (no map chunk for a document without a map), no request
 * leaving the app origin (the harness blocks and records), the theme followed by CSS alone (no redraw), the inline
 * error box with blockErrors, and the wheel scrolling the page over a map. The XSS corpus, map cases included, runs in
 * sanitize.spec.ts.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, RenderCompletedPayload } from '../../src/bridge/protocol';
import { violations, type CheckedElement } from '../unit/render/xssChecks';
import { APP_ORIGIN, openEditorPage, waitRendered } from './harness';

const FIXTURES = resolve(import.meta.dirname, '../../../../fixtures');
const fixture = (...parts: string[]): string => readFileSync(resolve(FIXTURES, ...parts), 'utf8');
const POLICY = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };

async function open(page: Page, content: string, seq: number, docId = `d${String(seq)}`): Promise<void> {
  const payload: DocOpenPayload = { docId, displayName: 'maps.md', languageId: 'markdown', newLineEol: 'lf', content, version: 1, readOnly: false, contentPolicy: POLICY };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  await page.evaluate((d) => window.__folioHost.emit('view.setMode', { docId: d, mode: 'rendered' }), docId);
  await waitRendered(page, seq);
}

async function completed(page: Page): Promise<RenderCompletedPayload[]> {
  return (await page.evaluate(() => window.__folioHost.events('render.completed'))) as RenderCompletedPayload[];
}

async function setTheme(page: Page, mode: 'light' | 'dark' | 'highContrast' | 'highContrastLight'): Promise<void> {
  await page.evaluate((m) => window.__folioHost.emit('theme.changed', { mode: m, accent: '#0078d4', reducedMotion: true }), mode);
  await expect(page.locator('html')).toHaveAttribute('data-folio-theme', mode);
}

/** The painted colours of the first map's shapes and the preview's link colour. */
async function mapColours(page: Page): Promise<{ areaStroke: string; point: string; bg: string; link: string; pageBg: string }> {
  return page.evaluate(() => {
    const css = (selector: string): CSSStyleDeclaration => getComputedStyle(document.querySelector(selector) ?? document.body);
    return {
      areaStroke: css('#folio-preview .folio-map .folio-map-area').stroke,
      point: css('#folio-preview .folio-map .folio-map-point').fill,
      bg: css('#folio-preview .folio-map .folio-map-bg').fill,
      link: getComputedStyle(document.querySelector('#folio-preview .folio-markdown') ?? document.body).getPropertyValue('--folio-md-link').trim(),
      pageBg: getComputedStyle(document.querySelector('#folio-preview .folio-markdown') ?? document.body).getPropertyValue('--folio-md-bg').trim(),
    };
  });
}

const MAP_CHUNK = /mapDraw-[\w-]+\.js$/;

test.describe('GeoJSON and TopoJSON maps', () => {
  test('the fixtures draw as SVG before render.completed, lazily, and nothing leaves the app origin', async ({ page }) => {
    const env = await openEditorPage(page);
    const requests: string[] = [];
    page.on('request', (r) => requests.push(r.url()));

    // A document without a map never loads the map chunk.
    await open(page, '# No maps\n\n```json\n{"type":"Point","coordinates":[0,0]}\n```\n', 1);
    expect(requests.filter((u) => MAP_CHUNK.test(u))).toEqual([]);

    await open(page, `${fixture('markdown', 'geojson.md')}\n${fixture('markdown', 'topojson.md')}`, 2);
    const pane = page.locator('#folio-preview');
    const maps = pane.locator('.folio-map');
    await expect(maps).toHaveCount(3);
    // render.completed came after every map settled: everything below is already true.
    expect(await page.locator('[data-folio-block-state="pending"]').count()).toBe(0);
    expect(await pane.locator('.folio-map[data-folio-block-state="done"] > svg.folio-map-svg').count()).toBe(3);
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ version: 1, blockErrors: 0 }));
    expect(requests.filter((u) => MAP_CHUNK.test(u))).toHaveLength(1);

    const first = maps.nth(0).locator('svg');
    await expect(first).toBeVisible();
    await expect(first.locator('path.folio-map-area')).toHaveCount(1);
    await expect(first.locator('path.folio-map-line')).toHaveCount(1);
    // The land lies under the shapes and is painted, but only just: the picture tests' tolerance does not notice it.
    const land = maps.nth(2).locator('svg > path.folio-map-land');
    await expect(land).toHaveCount(1);
    expect(await land.evaluate((el) => [el.getAttribute('d')?.startsWith('M'), getComputedStyle(el).fill !== 'none', el.nextElementSibling?.getAttribute('class')])).toEqual([true, true, 'folio-map-graticule']);
    await expect(first.locator('circle.folio-map-point')).toHaveCount(1);
    await expect(first).toHaveAttribute('role', 'img');
    await expect(first).toHaveAttribute('aria-label', 'Map of 3 features: 1 area, 1 line, 1 point. Dallas; A rough box; A line');
    await expect(maps.nth(1).locator('svg circle.folio-map-point')).toHaveCount(1);
    await expect(maps.nth(2).locator('svg path.folio-map-area')).toHaveCount(2);
    // Properties are title text (a hover tooltip), and the source is kept but never shown.
    await expect(first.locator('circle > title')).toHaveText('name: Dallas');
    await expect(pane.locator('.folio-map-source').first()).toBeHidden();
    // Shapes really paint inside the map: the polygon has an area and sits within the svg box.
    const boxes = await first.evaluate((svg) => {
      const s = svg.getBoundingClientRect();
      const a = svg.querySelector('.folio-map-area')?.getBoundingClientRect();
      return { s: { l: s.left, r: s.right, t: s.top, b: s.bottom, w: s.width }, a: a === undefined ? null : { l: a.left, r: a.right, t: a.top, b: a.bottom, w: a.width, h: a.height } };
    });
    expect(boxes.s.w).toBeGreaterThan(300);
    expect(boxes.a).not.toBeNull();
    expect(boxes.a?.w).toBeGreaterThan(50);
    expect(boxes.a?.h).toBeGreaterThan(20);
    expect(boxes.a?.l).toBeGreaterThanOrEqual(boxes.s.l);
    expect(boxes.a?.r).toBeLessThanOrEqual(boxes.s.r);

    // Nothing focusable, no link, no image, no handler, nothing outside the map scope.
    expect(await pane.locator('.folio-map a, .folio-map image, .folio-map img, .folio-map [tabindex], .folio-map foreignObject').count()).toBe(0);
    const shown = await page.evaluate(() => {
      const convert = (el: Element): CheckedElement => ({
        tag: el.localName,
        attrs: el.getAttributeNames().filter((n) => n !== 'data-folio-block-state').map((n) => [n, el.getAttribute(n) ?? ''] as const),
        children: [...el.children].map(convert),
      });
      return [...document.querySelectorAll('#folio-preview .folio-map')].map(convert);
    });
    expect(violations(shown, POLICY)).toEqual([]);

    // Only the app's own origin was asked for anything (the harness blocks everything else and records it).
    expect(requests.filter((u) => !u.startsWith(`${APP_ORIGIN}/`) && !u.startsWith('data:') && !u.startsWith('blob:'))).toEqual([]);
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('the theme restyles a map in place from the --folio-md-* colours (no redraw)', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('markdown', 'geojson.md'), 1);
    const svg = page.locator('#folio-preview .folio-map svg').first();
    await svg.evaluate((el) => {
      el.setAttribute('data-test-mark', 'first');
    });
    const seen: Record<string, Awaited<ReturnType<typeof mapColours>>> = {};
    for (const mode of ['light', 'dark', 'highContrast', 'highContrastLight'] as const) {
      await setTheme(page, mode);
      seen[mode] = await mapColours(page);
    }

    const rgb = (hex: string): string => {
      const digits = hex.length === 4 ? hex.slice(1).replace(/(.)/g, '$1$1') : hex.slice(1); // #ff0 is #ffff00
      const n = Number.parseInt(digits, 16);
      return `rgb(${String(n >> 16)}, ${String((n >> 8) & 255)}, ${String(n & 255)})`;
    };
    for (const mode of ['light', 'dark', 'highContrast', 'highContrastLight'] as const) {
      const c = seen[mode];
      expect(c?.areaStroke, mode).toBe(rgb(c?.link ?? ''));
      expect(c?.point, mode).toBe(rgb(c?.link ?? ''));
    }

    expect(seen['dark']?.areaStroke).not.toBe(seen['light']?.areaStroke);
    expect(seen['dark']?.bg).not.toBe(seen['light']?.bg);
    // The same svg element: CSS did it, nothing was drawn again.
    await expect(svg).toHaveAttribute('data-test-mark', 'first');
    expect(env.errors).toEqual([]);
  });

  test('malformed fences are inline error boxes counted in blockErrors; valid maps next to them still draw', async ({ page }) => {
    const env = await openEditorPage(page);
    await open(page, fixture('broken', 'geojson-malformed.md'), 1);
    const boxes = page.locator('#folio-preview .folio-map.folio-block-error');
    await expect(boxes).toHaveCount(4);
    await expect(boxes.nth(0)).toContainText('Map error');
    await expect(boxes.nth(0)).toContainText('The map is not valid JSON');
    await expect(boxes.nth(1)).toContainText('is not a GeoJSON geometry type');
    await expect(boxes.nth(2)).toContainText('outside the longitude/latitude range');
    await expect(boxes.nth(3)).toContainText('arc index 7 is out of range');
    expect((await completed(page)).at(-1)).toEqual(expect.objectContaining({ blockErrors: 4 }));
    await expect(page.locator('#folio-preview svg')).toHaveCount(0);

    await open(page, fixture('broken', 'mixed-valid-and-broken.md'), 2);
    await expect(page.locator('#folio-preview .folio-map')).toHaveCount(2);
    await expect(page.locator('#folio-preview .folio-map[data-folio-block-state="done"] > svg')).toHaveCount(1);
    await expect(page.locator('#folio-preview .folio-map.folio-block-error')).toHaveCount(1);
    await expect(page.locator('#folio-preview .folio-map.folio-block-error')).toContainText('"Teleporter" is not a GeoJSON geometry type');
    await expect(page.locator('#folio-preview')).toContainText('Final paragraph');
    expect(env.blocked).toEqual([]);
    expect(env.errors).toEqual([]);
  });

  test('the wheel over a map scrolls the page (a map never traps scrolling)', async ({ page }) => {
    const env = await openEditorPage(page);
    const filler = Array.from({ length: 60 }, (_, i) => `Paragraph ${String(i)} of filler text.`).join('\n\n');
    await open(page, `# Top\n\n${fixture('markdown', 'geojson.md')}\n\n${filler}\n`, 1);
    const map = page.locator('#folio-preview .folio-map svg').first();
    await map.scrollIntoViewIfNeeded();
    const scroller = await page.evaluate(() => {
      let el: HTMLElement | null = document.querySelector('#folio-preview .folio-map');
      while (el !== null && !(el.scrollHeight > el.clientHeight && /auto|scroll/.test(getComputedStyle(el).overflowY))) el = el.parentElement;
      return el === null ? null : el.id || el.className;
    });
    expect(scroller).not.toBeNull();
    const scrollTop = (): Promise<number> =>
      page.evaluate(() => {
        let el: HTMLElement | null = document.querySelector('#folio-preview .folio-map');
        while (el !== null && !(el.scrollHeight > el.clientHeight && /auto|scroll/.test(getComputedStyle(el).overflowY))) el = el.parentElement;
        return el?.scrollTop ?? -1;
      });
    const before = await scrollTop();
    const box = await map.boundingBox();
    if (box === null) throw new Error('the map has no box');
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
    await page.mouse.wheel(0, 300);
    await expect.poll(scrollTop).toBeGreaterThan(before);
    expect(env.errors).toEqual([]);
  });
});
