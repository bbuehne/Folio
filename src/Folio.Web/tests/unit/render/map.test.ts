// @vitest-environment jsdom
// The page side of map blocks (folio-7aq.9; ADR 0330 to 0333): Markdown fences to map scope roots in the worker,
// the SVG Folio builds and sanitizes (buildMapSvg), MapBlocks behind AsyncBlockHost (drawn before the run settles,
// error boxes counted, cache, lazy load, a failed load retried), and the scoped DOMPurify pass on hostile drawings.
// jsdom, not happy-dom: DOMPurify refuses to sanitize in place under happy-dom 21 (see patch.test.ts).
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { beforeAll, describe, expect, it } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { AsyncBlockHost, BLOCK_STATE_ATTRIBUTE, type BlockRunResult } from '../../../src/render/asyncBlockHost';
import { isScopedTag, scopedAttributeValue } from '../../../src/render/blockPolicy';
import { buildMapSvg, type MapDrawApi, MapBlocks } from '../../../src/render/map';
import * as mapDraw from '../../../src/render/mapDraw';
import type { MapDrawing } from '../../../src/render/mapDraw';
import { buildNode } from '../../../src/render/patch';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { fromDom, violations } from './xssChecks';

const POLICY: ContentPolicy = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };
const ROOT = resolve(import.meta.dirname, '../../../../..');
const fixture = (...parts: string[]): string => readFileSync(resolve(ROOT, 'fixtures', ...parts), 'utf8');

/** The page's own bookkeeping on a block (asyncBlockHost.ts) is not document content: the checks skip it. */
function checked(root: Element): ReturnType<typeof fromDom> {
  const copy = root.cloneNode(true) as Element;
  for (const el of copy.querySelectorAll('[data-folio-block-state]')) el.removeAttribute('data-folio-block-state');
  return fromDom(copy);
}

/** Every element and attribute under `root` passes the map scope check. */
function expectInsideScope(root: Element): void {
  const bad: string[] = [];
  const visit = (el: Element): void => {
    if (!isScopedTag('map', el.localName)) bad.push(`<${el.tagName}>`);
    for (const name of el.getAttributeNames()) {
      const value = el.getAttribute(name) ?? '';
      if (scopedAttributeValue('map', el.localName, name, value, false) !== value) bad.push(`<${el.tagName} ${name}="${value.slice(0, 60)}">`);
    }

    for (const child of el.children) visit(child);
  };
  visit(root);
  expect(bad).toEqual([]);
}

function mapBlock(text: string, language: 'geojson' | 'topojson' = 'geojson'): HTMLElement {
  const el = document.createElement('div');
  el.className = 'folio-map';
  el.setAttribute('data-folio-block', 'map');
  el.setAttribute('data-folio-lang', language);
  const pre = document.createElement('pre');
  pre.className = 'folio-map-source';
  pre.textContent = text;
  el.append(pre);
  return el;
}

async function settle(result: BlockRunResult | Promise<BlockRunResult>): Promise<BlockRunResult> {
  return result;
}

const POINT = '{"type":"Feature","properties":{"name":"Dallas","note":"<b onmouseover=window.__pwned=1>bold</b>"},"geometry":{"type":"Point","coordinates":[-96.797,32.7767]}}';
const BOX = '{"type":"Polygon","coordinates":[[[-97.5,32.4],[-96,32.4],[-96,33.2],[-97.5,33.2],[-97.5,32.4]]]}';

describe('Markdown fences become map scope roots', () => {
  let renderer: MarkdownRenderer;
  beforeAll(async () => {
    renderer = new MarkdownRenderer();
    await renderer.renderAsync({ id: 0, text: 'x', baseId: null });
  });

  async function page(markdown: string): Promise<HTMLElement> {
    const response = await renderer.renderAsync({ id: 1, text: markdown, baseId: null });
    const root = document.createElement('div');
    for (const b of response.blocks) if (b.node !== undefined) root.append(buildNode(document, b.node, POLICY));
    document.body.replaceChildren(root);
    return root;
  }

  it('```geojson and ```topojson keep the fence text and the language, and nothing else', async () => {
    const root = await page(fixture('markdown', 'geojson.md') + '\n' + fixture('markdown', 'topojson.md'));
    const blocks = root.querySelectorAll('[data-folio-block="map"]');
    expect(blocks).toHaveLength(3);
    expect([...blocks].map((b) => b.getAttribute('data-folio-lang'))).toEqual(['geojson', 'geojson', 'topojson']);
    expect(blocks[1]?.querySelector('pre.folio-map-source')?.textContent).toBe('{"type": "Point", "coordinates": [-0.1276, 51.5072]}');
    expect(blocks[0]?.getAttribute('data-source-start')).not.toBeNull();
    expect(blocks[0]?.className).toBe('folio-map');
    expect(blocks[0]?.children).toHaveLength(1);
    expect(violations(fromDom(root), POLICY)).toEqual([]);
  });

  it('other languages are still code, and raw html cannot forge a map scope', async () => {
    const root = await page(
      '```json\n{"type":"Point","coordinates":[0,0]}\n```\n\n' +
        '<div data-folio-block="map" data-folio-lang="geojson" class="folio-map"><pre class="folio-map-source">{"type":"Point","coordinates":[0,0]}</pre>' +
        '<svg onload="window.__pwned=1"><a href="javascript:window.__pwned=1"><circle r="5"/></a><image href="https://evil.test/x.png"/></svg></div>',
    );
    expect(root.querySelectorAll('[data-folio-block="map"]')).toHaveLength(0);
    expect(root.querySelectorAll('[data-folio-block="code"]')).toHaveLength(1);
    expect(root.querySelectorAll('svg, a, image')).toHaveLength(0);
    expect(violations(fromDom(root), POLICY)).toEqual([]);
  });
});

describe('buildMapSvg', () => {
  it('builds the drawing as SVG inside the map scope, with properties as title text', () => {
    const svg = buildMapSvg(document, mapDraw.drawMap(mapDraw.parseMap(`{"type":"FeatureCollection","features":[${POINT},{"type":"Feature","properties":{"name":"Box"},"geometry":${BOX}}]}`, 'geojson')));
    expect(svg.namespaceURI).toBe('http://www.w3.org/2000/svg');
    expect(svg.getAttribute('role')).toBe('img');
    expect(svg.getAttribute('aria-label')).toBe('Map of 2 features: 1 area, 1 point. Dallas; Box');
    expect(svg.querySelectorAll('path.folio-map-area')).toHaveLength(1);
    expect(svg.querySelectorAll('circle.folio-map-point')).toHaveLength(1);
    const title = svg.querySelector('circle > title');
    expect(title?.textContent).toBe('name: Dallas\nnote: <b onmouseover=window.__pwned=1>bold</b>');
    expect(title?.children).toHaveLength(0); // text, never parsed
    expect(svg.querySelectorAll('b, [onmouseover]')).toHaveLength(0);
    expectInsideScope(svg);
  });

  it('drops whatever a hostile drawing smuggles into attributes', () => {
    const hostile: MapDrawing = {
      width: 640,
      height: 200,
      land: 'M0 0 L1 1 Z url(https://evil.test/)',
      graticule: 'M0 0 url(https://evil.test/)',
      areas: [{ d: 'M0 0 L1 1 Z', title: '</title><script>window.__pwned=1</script>' }],
      lines: [{ d: 'javascript:window.__pwned=1', title: null }],
      points: [{ cx: 'expression(alert(1))', cy: '10', title: null }],
      label: '" onload="window.__pwned=1',
    };
    const svg = buildMapSvg(document, hostile);
    expect(svg.querySelector('.folio-map-land')?.hasAttribute('d')).toBe(false);
    expect(svg.querySelector('.folio-map-graticule')?.hasAttribute('d')).toBe(false);
    expect(svg.querySelector('.folio-map-line')?.hasAttribute('d')).toBe(false);
    expect(svg.querySelector('circle')?.hasAttribute('cx')).toBe(false);
    expect(svg.querySelector('path.folio-map-area > title')?.textContent).toBe('</title><script>window.__pwned=1</script>');
    expect(svg.querySelectorAll('script')).toHaveLength(0);
    expect(svg.getAttribute('aria-label')).toBe('" onload="window.__pwned=1'); // a plain attribute value
    expect(svg.hasAttribute('onload')).toBe(false);
    expectInsideScope(svg);
  });
});

describe('MapBlocks behind AsyncBlockHost', () => {
  function setup(load?: () => Promise<MapDrawApi>, timeoutMs?: number): { root: HTMLElement; blocks: MapBlocks; host: AsyncBlockHost } {
    const root = document.createElement('div');
    root.className = 'folio-markdown';
    document.body.replaceChildren(root);
    const blocks = new MapBlocks(load === undefined ? {} : { load });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()], ...(timeoutMs === undefined ? {} : { timeoutMs }) });
    return { root, blocks, host };
  }

  it('draws every map before the run settles, keeps the source, and counts errors as inline boxes', async () => {
    const { root, blocks, host } = setup();
    root.append(mapBlock(POINT), mapBlock(fixture('markdown', 'topojson.md').split('```topojson\n')[1]?.split('\n```')[0] ?? '', 'topojson'), mapBlock('{"type":"Teleporter"}'), mapBlock('{"type":"Point"'));
    const run = host.run(root);
    expect(run).toBeInstanceOf(Promise);
    const result = await settle(run);
    expect(result).toEqual({ blocks: 4, errors: 2 });
    const maps = [...root.querySelectorAll<HTMLElement>('.folio-map')];
    expect(maps.map((m) => m.getAttribute(BLOCK_STATE_ATTRIBUTE))).toEqual(['done', 'done', 'error', 'error']);
    expect(maps[0]?.querySelector(':scope > svg.folio-map-svg circle')).not.toBeNull();
    expect(maps[0]?.querySelector(':scope > pre.folio-map-source')).not.toBeNull();
    expect(maps[1]?.querySelectorAll(':scope > svg path.folio-map-area')).toHaveLength(2);
    expect(maps[2]?.textContent).toContain('Map error');
    expect(maps[2]?.textContent).toContain('is not a GeoJSON geometry type');
    expect(maps[3]?.textContent).toContain('The map is not valid JSON');
    expect(maps[2]?.classList.contains('folio-block-error')).toBe(true);
    expect(blocks.draws).toBe(4);
    for (const m of maps.slice(0, 2)) expectInsideScope(m.querySelector('svg') ?? m);
    // The drawn maps are document content inside the scope; the error boxes are the page's own (showBlockError).
    const drawn = document.createElement('div');
    drawn.append(...maps.slice(0, 2).map((m) => m.cloneNode(true)));
    expect(violations(checked(drawn), POLICY)).toEqual([]);
  });

  it('caches by language and text: a duplicate or a re-mounted block draws once', async () => {
    const { root, blocks, host } = setup();
    root.append(mapBlock(BOX), mapBlock(BOX), mapBlock(BOX, 'topojson'));
    expect(await settle(host.run(root))).toEqual({ blocks: 3, errors: 1 }); // the topojson fence holds GeoJSON
    expect(blocks.draws).toBe(2);
    root.append(mapBlock(BOX));
    expect(await settle(host.run(root))).toEqual({ blocks: 1, errors: 0 });
    expect(blocks.draws).toBe(2);
    expect(blocks.cacheSize).toBe(2);
  });

  it('loads the drawing code once, on the first map, and retries a failed load', async () => {
    let loads = 0;
    let fail = true;
    const { root, host } = setup(() => {
      loads++;
      return fail ? Promise.reject(new Error('chunk missing')) : Promise.resolve(mapDraw);
    });
    expect(loads).toBe(0);
    root.append(mapBlock(POINT));
    expect(await settle(host.run(root))).toEqual({ blocks: 1, errors: 1 });
    expect(root.textContent).toContain('The map code could not be loaded: chunk missing');
    fail = false;
    root.append(mapBlock(POINT), mapBlock(BOX));
    expect(await settle(host.run(root))).toEqual({ blocks: 2, errors: 0 });
    expect(loads).toBe(2);
  });

  it('a block without its source is an error; a block cleared meanwhile is left alone', async () => {
    const { root, host } = setup();
    const empty = document.createElement('div');
    empty.setAttribute('data-folio-block', 'map');
    root.append(empty);
    expect(await settle(host.run(root))).toEqual({ blocks: 1, errors: 1 });
    expect(empty.textContent).toContain('The map source is missing.');

    const block = mapBlock(BOX);
    root.append(block);
    const pending = host.run(root);
    host.reset();
    expect(await settle(pending)).toEqual({ blocks: 1, errors: 0 });
    expect(block.querySelector('svg')).toBeNull();
  });
});
