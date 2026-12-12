// @vitest-environment jsdom
// The page side of chart blocks (folio-7aq.8; ADR 0300 to 0303): the vega scope allowlist on real Vega SVG,
// the SVG sanitizer against hostile strings, VegaBlocks (cache, themes, errors, ids) behind AsyncBlockHost,
// and the Markdown fence to scope root step. jsdom, not happy-dom: DOMPurify refuses to sanitize in place under
// happy-dom 21 (see patch.test.ts).
import { beforeAll, describe, expect, it, vi } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { AsyncBlockHost, BLOCK_STATE_ATTRIBUTE } from '../../../src/render/asyncBlockHost';
import { isScopedTag, scopedAttributeValue } from '../../../src/render/blockPolicy';
import { buildNode } from '../../../src/render/patch';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { type ChartBackend, sanitizeChartSvg, THEME_ATTRIBUTE, VegaBlocks } from '../../../src/render/vega';
import { vegaAttributeValue } from '../../../src/render/vegaPolicy';
import { createDataReader } from '../../../src/render/chartData';
import { type ChartTheme, renderChartSvg } from '../../../src/render/vegaRender';
import { fromDom, violations } from './xssChecks';
import { MORE_SPECS } from './vegaMoreSpecs';
import { BAR_VEGA, BAR_VEGA_LITE, LAYERED_VEGA_LITE, LINE_VEGA_LITE, SCATTER_VEGA_LITE, stringify } from './vegaSpecs';

const POLICY: ContentPolicy = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };
const LIGHT: ChartTheme = { scheme: 'light', fg: '#1f2328', muted: '#59636e', border: '#d1d9e0', font: 'sans-serif' };
const DARK: ChartTheme = { scheme: 'dark', fg: '#e6edf3', muted: '#9198a1', border: '#3d444d', font: 'sans-serif' };

beforeAll(() => {
  // jsdom has no canvas: Vega falls back to estimated text widths (and jsdom would log "not implemented").
  Object.defineProperty(HTMLCanvasElement.prototype, 'getContext', { configurable: true, value: () => null });
});

const real = (spec: unknown, language: 'vega' | 'vega-lite' = 'vega-lite', theme: ChartTheme = LIGHT): Promise<string> =>
  renderChartSvg({ language, source: stringify(spec), theme });

const SPECS = [
  ['bar', BAR_VEGA_LITE, 'vega-lite'],
  ['line', LINE_VEGA_LITE, 'vega-lite'],
  ['scatter', SCATTER_VEGA_LITE, 'vega-lite'],
  ['layered', LAYERED_VEGA_LITE, 'vega-lite'],
  ['a Vega spec with a link, a tooltip, an image mark and a gradient', BAR_VEGA, 'vega'],
  ...MORE_SPECS.map(([name, spec]) => [name, spec, 'vega-lite'] as const),
] as const;

/** The page's own bookkeeping on a block (asyncBlockHost.ts) is not document content: the checks skip it. */
function checked(root: Element): ReturnType<typeof fromDom> {
  const copy = root.cloneNode(true) as Element;
  for (const el of copy.querySelectorAll('[data-folio-block-state]')) el.removeAttribute('data-folio-block-state');
  return fromDom(copy);
}

/** Every element and attribute of `root` passes the vega scope check (the page-side barrier's own rules). */
function expectInsideScope(root: Element): void {
  const bad: string[] = [];
  const visit = (el: Element): void => {
    if (!isScopedTag('vega', el.localName) && !isScopedTag('vega', el.tagName)) bad.push(`<${el.tagName}>`);
    for (const name of el.getAttributeNames()) {
      const value = el.getAttribute(name) ?? '';
      if (scopedAttributeValue('vega', el.localName, name, value, false) !== value) bad.push(`<${el.tagName} ${name}="${value.slice(0, 60)}">`);
    }

    for (const child of el.children) visit(child);
  };
  visit(root);
  expect(bad).toEqual([]);
}

describe('sanitizeChartSvg on real Vega output', () => {
  it.each(SPECS)('%s keeps its chart and nothing outside the allowlist', async (_name, spec, language) => {
    const svg = sanitizeChartSvg(document, await real(spec, language));
    expect(svg.localName).toBe('svg');
    expect(svg.namespaceURI).toBe('http://www.w3.org/2000/svg');
    expect(svg.querySelectorAll('path, rect, line, text').length).toBeGreaterThan(2);
    expect(svg.querySelectorAll('a, image, script, style, foreignObject, use, animate, set, filter').length).toBe(0);
    expectInsideScope(svg);
    expect(svg.outerHTML).not.toMatch(/evil\.example|javascript:|href=/);
    for (const el of [svg, ...svg.querySelectorAll('*')]) {
      expect(el.hasAttribute('style')).toBe(false);
      for (const name of el.getAttributeNames()) expect(name.startsWith('on')).toBe(false);
    }
  });

  it.each(SPECS)('%s: every graphics-symbol left has a name; named ones keep their role (folio-8gx.2)', async (_name, spec, language) => {
    const raw = new DOMParser().parseFromString(await real(spec, language), 'image/svg+xml').documentElement;
    const named = (e: Element): boolean => (e.getAttribute('aria-label') ?? '').trim().length > 0 || [...e.children].some((c) => c.localName === 'title');
    const rawSymbols = [...raw.querySelectorAll('[role="graphics-symbol"]')];
    const svg = sanitizeChartSvg(document, new XMLSerializer().serializeToString(raw));
    const symbols = [...svg.querySelectorAll('[role="graphics-symbol"]')];
    expect(symbols.every(named)).toBe(true);
    expect(symbols).toHaveLength(rawSymbols.filter(named).length);
    for (const el of svg.querySelectorAll('[aria-roledescription]')) expect(el.hasAttribute('role')).toBe(true);
    // Every other role (graphics-document, graphics-object) is kept as Vega wrote it.
    const otherRoles = (root: Element): string[] => [root, ...root.querySelectorAll('[role]')].map((e) => e.getAttribute('role') ?? '').filter((r) => r !== '' && r !== 'graphics-symbol');
    expect(otherRoles(svg)).toEqual(otherRoles(raw));
  });

  it('the role check is not vacuous: real Vega output has unnamed symbols, and they lose the role', async () => {
    let unnamed = 0;
    for (const [, spec, language] of SPECS) {
      const raw = new DOMParser().parseFromString(await real(spec, language), 'image/svg+xml').documentElement;
      unnamed += [...raw.querySelectorAll('[role="graphics-symbol"]')].filter((e) => !e.hasAttribute('aria-label')).length;
    }

    expect(unnamed).toBeGreaterThan(0);
  });

  it.each(SPECS)('%s: everything Vega draws survives; only namespaces, links, images, event hints and unnamed symbol roles are dropped', async (_name, spec, language) => {
    const raw = new DOMParser().parseFromString(await real(spec, language), 'image/svg+xml').documentElement;
    const rawDrawing = [...raw.querySelectorAll('g, path, rect, line, text, tspan, circle, clipPath, linearGradient, radialGradient, stop')];
    const svg = sanitizeChartSvg(document, new XMLSerializer().serializeToString(raw));
    expect(svg.querySelectorAll('g, path, rect, line, text, tspan, circle, clipPath, linearGradient, radialGradient, stop')).toHaveLength(rawDrawing.length);
    const lost = new Map<string, number>();
    const attributes = (root: Element): string[] => [root, ...root.querySelectorAll('*')].flatMap((e) => e.getAttributeNames().map((n) => `${e.localName}.${n}`));
    const kept = new Map<string, number>();
    for (const a of attributes(svg)) kept.set(a, (kept.get(a) ?? 0) + 1);
    for (const a of attributes(raw)) lost.set(a, (lost.get(a) ?? 0) + 1);
    for (const [a, n] of kept) lost.set(a, (lost.get(a) ?? 0) - n);
    const dropped = [...lost].filter(([, n]) => n > 0).map(([a]) => a).filter((a) => !/^(?:svg\.(?:xmlns|xmlns:xlink|version)|image\.|a\.|.*\.pointer-events$|.*\.(?:role|aria-roledescription)$)/.test(a));
    expect(dropped).toEqual([]); // roles are checked by the test above
  });

  it('keeps the text of titles and labels (the accessible content of the chart)', async () => {
    const svg = sanitizeChartSvg(document, await real(BAR_VEGA_LITE));
    const text = [...svg.querySelectorAll('text')].map((t) => t.textContent);
    expect(text).toEqual(expect.arrayContaining(['Region', 'Sales (units)', 'Sales by region', 'North', 'West']));
  });

  it('unwraps links and keeps the marks inside them', async () => {
    const raw = await real(BAR_VEGA, 'vega');
    expect(raw).toContain('<a>'); // Vega wraps href-encoded marks in a link
    const svg = sanitizeChartSvg(document, raw);
    expect(svg.querySelectorAll('rect, path').length).toBeGreaterThan(3);
    expect(svg.querySelector('a')).toBeNull();
  });

  it('gives every chart its own ids and keeps every url(#id) pointing at an id of the same chart', async () => {
    const raw = await real(BAR_VEGA, 'vega');
    const one = sanitizeChartSvg(document, raw);
    const two = sanitizeChartSvg(document, raw);
    const ids = (svg: Element): string[] => [...svg.querySelectorAll('[id]')].map((e) => e.id);
    expect(ids(one).length).toBeGreaterThan(0);
    expect(ids(one).filter((id) => ids(two).includes(id))).toEqual([]);
    for (const svg of [one, two]) {
      const own = new Set(ids(svg));
      for (const el of svg.querySelectorAll('*')) {
        for (const name of ['clip-path', 'fill', 'stroke']) {
          const ref = /^url\(#(.+)\)$/.exec(el.getAttribute(name) ?? '');
          if (ref !== null) expect(own.has(ref[1] ?? '')).toBe(true);
        }
      }
    }
  });
});

describe('sanitizeChartSvg on hostile strings', () => {
  const wrap = (inner: string, attrs = ''): string => `<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100" height="100" ${attrs}>${inner}</svg>`;

  it.each([
    ['onload on svg', wrap('<rect width="1" height="1"/>', 'onload="window.__pwned=1"')],
    ['script', wrap('<script>window.__pwned=1</script><rect width="1" height="1"/>')],
    ['handler on a rect', wrap('<rect width="1" height="1" onclick="window.__pwned=1" onmouseover="window.__pwned=1"/>')],
    ['link with javascript href', wrap('<a href="javascript:window.__pwned=1"><rect width="1" height="1"/></a>')],
    ['link with xlink:href', wrap('<a xlink:href="javascript:window.__pwned=1"><rect width="1" height="1"/></a>')],
    ['image with a remote href', wrap('<image href="https://evil.example/x.png" xlink:href="https://evil.example/x.png" width="1" height="1"/>')],
    ['use of a remote document', wrap('<use href="https://evil.example/x.svg#a"/><use xlink:href="data:image/svg+xml;base64,AAAA"/>')],
    ['foreignObject with html', wrap('<foreignObject width="10" height="10"><img src="x" onerror="window.__pwned=1"/></foreignObject>')],
    ['animate and set', wrap('<a><animate attributeName="href" values="javascript:window.__pwned=1"/><set attributeName="href" to="javascript:1"/><rect width="1" height="1"/></a>')],
    ['a style element and attribute', wrap('<style>rect{fill:url(https://evil.example/)}</style><rect width="1" height="1" style="fill:url(https://evil.example/)"/>')],
    ['fill with a remote url', wrap('<rect width="1" height="1" fill="url(https://evil.example/a)"/>')],
    ['fill with a data url', wrap('<rect width="1" height="1" fill="url(data:image/svg+xml,x)"/>')],
    ['fill with css injection', wrap('<rect width="1" height="1" fill="red;background:url(https://evil.example/)"/>')],
    ['clip-path to another document', wrap('<rect width="1" height="1" clip-path="url(https://evil.example/x.svg#c)"/>')],
    ['filter and mask', wrap('<rect width="1" height="1" filter="url(#f)" mask="url(#m)"/><filter id="f"><feImage href="https://evil.example/x"/></filter>')],
    ['transform with a function', wrap('<g transform="translate(1,2) url(https://evil.example/)"><rect width="1" height="1"/></g>')],
    ['font-family with a break-out', wrap('<text font-family="x;} * {display:none}" font-size="10px">t</text>')],
    ['class forging an app class', wrap('<g class="folio-remote-bar folio-code-tools"><rect width="1" height="1"/></g>')],
    ['id forging an app id', wrap('<g id="app"><rect width="1" height="1"/></g>')],
    ['a nested html in svg', wrap('<g><div xmlns="http://www.w3.org/1999/xhtml"><img src="x" onerror="window.__pwned=1"/></div></g>')],
    ['a root-level script after svg', `${wrap('<rect width="1" height="1"/>')}<script xmlns="http://www.w3.org/2000/svg">window.__pwned=1</script>`],
  ])('%s', (_name, svg) => {
    let chart: Element | undefined;
    try {
      chart = sanitizeChartSvg(document, svg);
    } catch {
      return; // refused outright is fine
    }

    expectInsideScope(chart);
    expect(chart.outerHTML).not.toMatch(/javascript:|evil\.example|onerror|onload|onclick|__pwned|<script|<style|<image|<use|<foreignObject|xlink|href|style=/i);
    expect(chart.querySelectorAll('[class]').length === 0 || [...chart.querySelectorAll('[class]')].every((e) => !/folio-(?:remote|code-tools)/.test(e.className))).toBe(true);
    expect(chart.querySelector('#app')).toBeNull();
  });

  it('is not vacuous: hostile parts are removed and the harmless rest of the chart stays', () => {
    const chart = sanitizeChartSvg(
      document,
      wrap('<script>window.__pwned=1</script><a href="javascript:1"><rect width="3" height="4" fill="red" onclick="x()" style="fill:url(https://evil.example/)"/></a><image href="https://evil.example/p.png"/>', 'onload="window.__pwned=1"'),
    );
    const rect = chart.querySelector('rect');
    expect(rect?.getAttributeNames().sort()).toEqual(['fill', 'height', 'width']);
    expect(chart.getAttributeNames().sort()).toEqual(['height', 'width']);
    expect(chart.querySelector('script, a, image')).toBeNull();
  });

  it.each([
    ['not xml', 'this is not svg'],
    ['a doctype with an entity', '<!DOCTYPE svg [<!ENTITY x "y">]><svg xmlns="http://www.w3.org/2000/svg" width="1" height="1">&x;</svg>'],
    ['not an svg root', '<html xmlns="http://www.w3.org/1999/xhtml"><body><img src="x" onerror="window.__pwned=1"/></body></html>'],
    ['malformed', '<svg xmlns="http://www.w3.org/2000/svg"><g></svg>'],
    ['a comment', '<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"><!-- x --></svg>'],
    ['a gigantic chart', '<svg xmlns="http://www.w3.org/2000/svg" width="1000000" height="10"><rect width="1" height="1"/></svg>'],
  ])('refuses %s', (_name, svg) => {
    expect(() => sanitizeChartSvg(document, svg)).toThrow();
  });
});

describe('the attribute grammar', () => {
  const ok = (tag: string, name: string, value: string): void => {
    expect(vegaAttributeValue(tag, name, value, false), `${tag} ${name}=${value}`).toBe(value);
  };
  const no = (tag: string, name: string, value: string): void => {
    expect(vegaAttributeValue(tag, name, value, false), `${tag} ${name}=${value}`).toBeNull();
  };

  it('accepts what Vega writes', () => {
    ok('path', 'd', 'M0.5,0.5h60v300h-60Z');
    ok('path', 'd', 'M1e-3,2L3.5e2,4');
    ok('g', 'transform', 'translate(43,33)');
    ok('text', 'transform', 'translate(9.5,7) rotate(270) translate(0,3)');
    ok('text', 'font-family', 'Segoe UI, sans-serif');
    ok('text', 'font-size', '10px');
    ok('rect', 'fill', 'url(#gradient_0)');
    ok('rect', 'fill', 'rgba(1, 2, 3, 0.5)');
    ok('rect', 'fill', '#4c78a8');
    ok('rect', 'fill', 'steelblue');
    ok('rect', 'fill', 'none');
    ok('g', 'clip-path', 'url(#clip1)');
    ok('line', 'stroke-dasharray', '4,2');
    ok('svg', 'viewbox', '0 0 150 368');
    ok('stop', 'stop-color', '#9ecae9');
  });

  it('refuses what could do harm', () => {
    no('rect', 'fill', 'url(https://evil.example/x)');
    no('rect', 'fill', 'url(#a) red');
    no('rect', 'fill', 'var(--folio-md-fg)');
    no('rect', 'fill', 'expression(alert(1))');
    no('rect', 'fill', 'red;background:url(x)');
    no('rect', 'stroke', 'url(javascript:1)');
    no('g', 'transform', 'translate(1,2) url(x)');
    no('g', 'style', 'fill:red');
    no('g', 'onclick', 'x()');
    no('a', 'href', 'javascript:1');
    no('rect', 'href', 'x');
    no('rect', 'xlink:href', 'x');
    no('rect', 'filter', 'url(#f)');
    no('rect', 'mask', 'url(#f)');
    no('g', 'clip-path', 'url(x.svg#c)');
    no('text', 'font-family', 'x;}');
    no('text', 'font-size', 'calc(1px + 2px)');
    no('path', 'd', 'M0,0 url(x)');
    no('g', 'id', 'x');
    no('clippath', 'id', 'a b');
    no('g', 'pointer-events', 'all');
    no('g', 'class', 'folio-code-tools');
    no('g', 'role', 'button');
  });

  it('only the root carries the block attributes', () => {
    expect(vegaAttributeValue('div', 'data-folio-block', 'vega', true)).toBe('vega');
    expect(vegaAttributeValue('div', 'data-folio-block', 'vega', false)).toBeNull();
    expect(vegaAttributeValue('div', 'data-folio-block', 'math', true)).toBeNull();
    expect(vegaAttributeValue('div', 'data-folio-lang', 'vega-lite', true)).toBe('vega-lite');
    expect(vegaAttributeValue('div', 'data-folio-lang', 'ts', true)).toBeNull();
    expect(vegaAttributeValue('div', 'style', 'color:red', true)).toBeNull();
  });
});

describe('Markdown fences become vega scope roots', () => {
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

  it('```vega and ```vega-lite keep the spec text and the language, and nothing else', async () => {
    const root = await page('```vega-lite\n{"mark":"bar"}\n```\n\ntext\n\n```vega\n{"marks":[]}\n```\n');
    const blocks = root.querySelectorAll('[data-folio-block="vega"]');
    expect(blocks).toHaveLength(2);
    expect(blocks[0]?.getAttribute('data-folio-lang')).toBe('vega-lite');
    expect(blocks[0]?.querySelector('pre.folio-vega-source')?.textContent).toBe('{"mark":"bar"}');
    expect(blocks[1]?.getAttribute('data-folio-lang')).toBe('vega');
    expect(violations(fromDom(root), POLICY)).toEqual([]);
  });

  it('other languages are still code, and raw html cannot forge a vega scope', async () => {
    const root = await page('```json\n{"mark":"bar"}\n```\n\n<div data-folio-block="vega" data-folio-lang="vega"><pre class="folio-vega-source">{}</pre></div>');
    expect(root.querySelectorAll('[data-folio-block="vega"]')).toHaveLength(0);
    expect(root.querySelectorAll('[data-folio-block="code"]')).toHaveLength(1);
  });
});

// ---- VegaBlocks -------------------------------------------------------------------------------------------------------

function chartBlock(spec: unknown, language: 'vega' | 'vega-lite' = 'vega-lite'): HTMLElement {
  const el = document.createElement('div');
  el.className = 'folio-vega';
  el.setAttribute('data-folio-block', 'vega');
  el.setAttribute('data-folio-lang', language);
  const pre = document.createElement('pre');
  pre.className = 'folio-vega-source';
  pre.textContent = typeof spec === 'string' ? spec : stringify(spec);
  el.append(pre);
  return el;
}

function fakeBackend(): ChartBackend & { calls: { language: string; source: string; theme: ChartTheme }[] } {
  const backend = {
    calls: [] as { language: string; source: string; theme: ChartTheme }[],
    async render(request: { language: 'vega' | 'vega-lite'; source: string; theme: ChartTheme }): Promise<string> {
      backend.calls.push(request);
      return renderChartSvg(request);
    },
    dispose(): void {},
  };
  return backend;
}

function setup(theme: () => ChartTheme = () => LIGHT, timeoutMs?: number): { root: HTMLElement; blocks: VegaBlocks; host: AsyncBlockHost; backend: ReturnType<typeof fakeBackend> } {
  const root = document.createElement('div');
  document.body.replaceChildren(root);
  const backend = fakeBackend();
  const blocks = new VegaBlocks({ root, backend, readTheme: theme });
  const host = new AsyncBlockHost({ renderers: [blocks.renderer()], ...(timeoutMs === undefined ? {} : { timeoutMs }) });
  return { root, blocks, host, backend };
}

describe('VegaBlocks behind AsyncBlockHost', () => {
  it('renders a chart: pending, then done, with the svg next to the hidden source', async () => {
    const { root, host } = setup();
    const el = chartBlock(BAR_VEGA_LITE);
    root.append(el);
    const result = host.run(root);
    expect(el.getAttribute(BLOCK_STATE_ATTRIBUTE)).toBe('pending');
    expect(await result).toEqual({ blocks: 1, errors: 0 });
    expect(el.getAttribute(BLOCK_STATE_ATTRIBUTE)).toBe('done');
    expect(el.querySelector(':scope > svg')).not.toBeNull();
    expect(el.querySelector(':scope > pre.folio-vega-source')).not.toBeNull();
    expect(el.getAttribute(THEME_ATTRIBUTE)).toBe('light');
    expect(violations(checked(root), POLICY)).toEqual([]);
  });

  it('several charts on one page get distinct ids', async () => {
    const { root, host } = setup();
    for (let i = 0; i < 3; i++) root.append(chartBlock(BAR_VEGA, 'vega'));
    expect(await host.run(root)).toEqual({ blocks: 3, errors: 0 });
    const ids = [...root.querySelectorAll('[id]')].map((e) => e.id);
    expect(ids.length).toBeGreaterThan(2);
    expect(new Set(ids).size).toBe(ids.length);
    expect(violations(checked(root), POLICY)).toEqual([]);
  });

  it('caches by spec text and theme: an identical spec renders once', async () => {
    const { root, host, backend, blocks } = setup();
    root.append(chartBlock(BAR_VEGA_LITE), chartBlock(BAR_VEGA_LITE), chartBlock(LINE_VEGA_LITE));
    await host.run(root);
    expect(backend.calls).toHaveLength(2); // the two identical specs are rendered once
    const before = backend.calls.length;
    const again = chartBlock(BAR_VEGA_LITE);
    root.append(again);
    await host.run(root);
    expect(backend.calls).toHaveLength(before);
    expect(blocks.cacheSize()).toBe(2);
    expect(again.querySelector('svg')).not.toBeNull();
  });

  it('an invalid spec is an inline error box, counted, and does not stop the other charts', async () => {
    const { root, host } = setup();
    const bad = chartBlock('{ not json');
    const good = chartBlock(BAR_VEGA_LITE);
    root.append(bad, good);
    expect(await host.run(root)).toEqual({ blocks: 2, errors: 1 });
    expect(bad.getAttribute(BLOCK_STATE_ATTRIBUTE)).toBe('error');
    expect(bad.classList.contains('folio-block-error')).toBe(true);
    expect(bad.textContent).toMatch(/Vega error.*not valid JSON/);
    expect(bad.querySelector('svg')).toBeNull();
    expect(good.getAttribute(BLOCK_STATE_ATTRIBUTE)).toBe('done');
  });

  it('a spec that loads data from a URL is an error box saying so', async () => {
    const { root, host } = setup();
    const el = chartBlock({ data: { url: 'https://evil.example/d.json' }, mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' } } });
    root.append(el);
    expect(await host.run(root)).toEqual({ blocks: 1, errors: 1 });
    expect(el.textContent).toContain('cannot load data');
    expect(el.querySelector('svg')).toBeNull();
  });

  it('a backend that never answers hits the host timeout and becomes an error box', async () => {
    const root = document.createElement('div');
    document.body.replaceChildren(root);
    const backend: ChartBackend = { render: () => new Promise<string>(() => undefined), dispose() {} };
    const blocks = new VegaBlocks({ root, backend, readTheme: () => LIGHT });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()], timeoutMs: 30 });
    const el = chartBlock(BAR_VEGA_LITE);
    root.append(el);
    expect(await host.run(root)).toEqual({ blocks: 1, errors: 1 });
    expect(el.textContent).toMatch(/did not finish rendering/);
  });

  it('an SVG the sanitizer refuses is an error box (hostile backend output)', async () => {
    const root = document.createElement('div');
    document.body.replaceChildren(root);
    const backend: ChartBackend = { render: () => Promise.resolve('<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"><!-- x --></svg>'), dispose() {} };
    const host = new AsyncBlockHost({ renderers: [new VegaBlocks({ root, backend, readTheme: () => LIGHT }).renderer()] });
    const el = chartBlock(BAR_VEGA_LITE);
    root.append(el);
    expect(await host.run(root)).toEqual({ blocks: 1, errors: 1 });
  });

  it('a block without a source is an error box', async () => {
    const { root, host } = setup();
    const el = chartBlock(BAR_VEGA_LITE);
    el.querySelector('pre')?.remove();
    root.append(el);
    expect(await host.run(root)).toEqual({ blocks: 1, errors: 1 });
    expect(el.textContent).toContain('no spec');
  });

  it('a theme change renders the charts again with the new colours', async () => {
    let current = LIGHT;
    const { root, host, backend } = setup(() => current);
    const el = chartBlock(BAR_VEGA_LITE);
    root.append(el);
    await host.run(root);
    expect(el.querySelector('text')?.getAttribute('fill')).toBe('#1f2328');
    current = DARK;
    document.documentElement.setAttribute('data-folio-theme', 'dark');
    await vi.waitFor(() => {
      expect(el.getAttribute(THEME_ATTRIBUTE)).toBe('dark');
    });
    expect([...el.querySelectorAll('text')].some((t) => t.getAttribute('fill') === '#e6edf3')).toBe(true);
    expect(el.querySelectorAll('svg')).toHaveLength(1);
    expect(backend.calls.map((c) => c.theme.scheme)).toEqual(['light', 'dark']);
    // ...and back, from the cache.
    current = LIGHT;
    document.documentElement.removeAttribute('data-folio-theme');
    await vi.waitFor(() => {
      expect(el.getAttribute(THEME_ATTRIBUTE)).toBe('light');
    });
    expect(backend.calls).toHaveLength(2);
  });

  it('a clone of a rendered chart (the patcher copies duplicates) renders again from the cache', async () => {
    const { root, host, backend } = setup();
    const el = chartBlock(BAR_VEGA_LITE);
    root.append(el);
    await host.run(root);
    const clone = el.cloneNode(true) as HTMLElement;
    clone.removeAttribute(BLOCK_STATE_ATTRIBUTE);
    root.append(clone);
    await host.run(root);
    expect(clone.querySelectorAll('svg')).toHaveLength(1);
    expect(backend.calls).toHaveLength(1);
  });
});

describe('VegaBlocks with data files (folio-7aq.20, ADR 0310)', () => {
  const CSV = 'Horsepower,Miles_per_Gallon\n130,18\n165,15\n';
  const scatter = (url: string): unknown => ({
    width: 100,
    height: 80,
    data: { url },
    mark: 'point',
    encoding: { x: { field: 'Horsepower', type: 'quantitative' }, y: { field: 'Miles_per_Gallon', type: 'quantitative' } },
  });

  function dataSetup(files: Record<string, string>): { root: HTMLElement; blocks: VegaBlocks; host: AsyncBlockHost; requests: string[] } {
    const root = document.createElement('div');
    document.body.replaceChildren(root);
    const requests: string[] = [];
    const backend: ChartBackend = {
      render: (request) => {
        const data = request.data;
        return renderChartSvg(request, data === undefined ? undefined : (url) => data.read(url));
      },
      dispose: () => undefined,
    };
    const blocks = new VegaBlocks({
      root,
      backend,
      readTheme: () => LIGHT,
      dataReader: () =>
        createDataReader(POLICY, (path) => {
          requests.push(path);
          const text = files[path];
          return text === undefined ? Promise.reject(new Error('no such file next to the document')) : Promise.resolve(text);
        }),
    });
    return { root, blocks, host: new AsyncBlockHost({ renderers: [blocks.renderer()] }), requests };
  }

  it('a chart with a relative data file renders, is never cached, and reads the file again next time', async () => {
    const { root, blocks, host, requests } = dataSetup({ 'data.csv': CSV });
    const el = chartBlock(scatter('data.csv'));
    root.append(el);
    expect(await host.run(root)).toEqual({ blocks: 1, errors: 0 });
    expect(el.querySelector(':scope > svg')).not.toBeNull();
    expect(violations(checked(root), POLICY)).toEqual([]);
    expect(requests).toEqual(['data.csv']);
    expect(blocks.cacheSize()).toBe(0);
    const again = chartBlock(scatter('data.csv'));
    root.append(again);
    expect(await host.run(root)).toEqual({ blocks: 1, errors: 0 });
    expect(requests).toEqual(['data.csv', 'data.csv']);
  });

  it('a ../ data URL and a missing file are inline error boxes; inline charts still render and are cached', async () => {
    const { root, blocks, host, requests } = dataSetup({});
    const outside = chartBlock(scatter('../x.csv'));
    const missing = chartBlock(scatter('missing.csv'));
    const inline = chartBlock(BAR_VEGA_LITE);
    root.append(outside, missing, inline);
    expect(await host.run(root)).toEqual({ blocks: 3, errors: 2 });
    expect(outside.textContent).toMatch(/cannot load data from \.\.\/x\.csv: the file is outside/);
    expect(missing.textContent).toMatch(/no such file next to the document/);
    expect(inline.getAttribute(BLOCK_STATE_ATTRIBUTE)).toBe('done');
    expect(requests).toEqual(['missing.csv']);
    expect(blocks.cacheSize()).toBe(1);
  });

  it('markup inside a data file stays text after sanitizing', async () => {
    const hostile = 'name,v\n"<img src=x onerror=alert(1)>",1\n"</text><script>alert(2)</script>",2\n"javascript:alert(3)",3\n';
    const { root, host } = dataSetup({ 'evil.csv': hostile });
    const el = chartBlock({
      data: { url: 'evil.csv' },
      mark: 'bar',
      encoding: { x: { field: 'name', type: 'nominal' }, y: { field: 'v', type: 'quantitative' }, href: { field: 'name', type: 'nominal' } },
    });
    root.append(el);
    expect(await host.run(root)).toEqual({ blocks: 1, errors: 0 });
    expect(el.querySelectorAll('img, script, a, foreignObject')).toHaveLength(0);
    expect(violations(checked(root), POLICY)).toEqual([]);
  });
});
