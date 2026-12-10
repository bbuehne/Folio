// The chart renderer in plain Node, as in the chart worker (no DOM): real Vega and Vega-Lite output,
// expressions without eval, the refusing loader, hostile specs (folio-7aq.8; ADR 0300, 0301).
import { describe, expect, it, vi } from 'vitest';
import {
  type ChartTheme,
  chartConfig,
  checkedTheme,
  LOAD_REFUSED,
  MAX_SPEC_CHARS,
  refusingLoader,
  renderChartSvg,
} from '../../../src/render/vegaRender';
import { BAR_VEGA, BAR_VEGA_LITE, LAYERED_VEGA_LITE, LINE_VEGA_LITE, SCATTER_VEGA_LITE, stringify } from './vegaSpecs';

const LIGHT: ChartTheme = { scheme: 'light', fg: '#1f2328', muted: '#59636e', border: '#d1d9e0', font: 'Segoe UI, sans-serif' };
const DARK: ChartTheme = { scheme: 'dark', fg: '#e6edf3', muted: '#9198a1', border: '#3d444d', font: 'Segoe UI, sans-serif' };

const render = (spec: unknown, language: 'vega' | 'vega-lite' = 'vega-lite', theme: ChartTheme = LIGHT): Promise<string> =>
  renderChartSvg({ language, source: typeof spec === 'string' ? spec : stringify(spec), theme });

describe('rendering real specs to SVG', () => {
  it.each([
    ['bar', BAR_VEGA_LITE, 'vega-lite'],
    ['line', LINE_VEGA_LITE, 'vega-lite'],
    ['scatter', SCATTER_VEGA_LITE, 'vega-lite'],
    ['layered', LAYERED_VEGA_LITE, 'vega-lite'],
    ['a Vega spec', BAR_VEGA, 'vega'],
  ] as const)('%s', async (_name, spec, language) => {
    const svg = await render(spec, language);
    expect(svg.startsWith('<svg')).toBe(true);
    expect(svg).toContain('role-axis');
  });

  it('puts the axis and chart titles in the SVG as text', async () => {
    const svg = await render(BAR_VEGA_LITE);
    expect(svg).toContain('>Region<');
    expect(svg).toContain('>Sales (units)<');
    expect(svg).toContain('>Sales by region<');
  });

  it('follows the theme: light and dark differ, and the spec still wins when it sets a background', async () => {
    const light = await render(BAR_VEGA_LITE, 'vega-lite', LIGHT);
    const dark = await render(BAR_VEGA_LITE, 'vega-lite', DARK);
    expect(light).toContain('fill="#1f2328"');
    expect(dark).toContain('fill="#e6edf3"');
    expect(dark).not.toContain('#1f2328');
    const own = await render({ ...BAR_VEGA_LITE, background: 'white' }, 'vega-lite', DARK);
    expect(own).toContain('fill="#1f2328"'); // dark text on the author's white
    expect(own).toContain('fill="white"');
  });

  it('a theme value that is not a colour or a font never reaches the config', () => {
    const t = checkedTheme({ scheme: 'dark', fg: 'red;} body{display:none', muted: 'url(javascript:x)', border: '#abc', font: "x');alert(1);('" });
    expect(t.fg).toBe('#e6edf3');
    expect(t.muted).toBe('#9198a1');
    expect(t.border).toBe('#abc');
    expect(t.font).toBe('sans-serif');
    expect(JSON.stringify(chartConfig(t))).not.toContain('alert');
  });
});

describe('expressions run without eval', () => {
  it('Vega-Lite calculate and filter, and a Vega signal and formula, evaluate through the interpreter', async () => {
    // Any use of the Function constructor (what `new Function` code generation needs) fails loudly while this test renders.
    const original = globalThis.Function;
    const guard = function (): never {
      throw new Error('Function constructor called');
    };
    guard.prototype = original.prototype;
    Object.defineProperty(globalThis, 'Function', { configurable: true, writable: true, value: guard });
    try {
      expect(() => Reflect.construct(globalThis.Function, ['return 1'])).toThrow('Function constructor called'); // the guard itself works
      const svg = await render({
        data: { values: [{ a: 1 }, { a: 2 }, { a: 3 }] },
        transform: [{ calculate: 'datum.a * 10', as: 'b' }, { filter: 'datum.b > 10' }],
        mark: 'bar',
        encoding: { x: { field: 'a', type: 'ordinal' }, y: { field: 'b', type: 'quantitative' } },
      });
      expect(svg).toContain('role-mark');
      const vega = await render(
        {
          width: 100,
          height: 50,
          signals: [{ name: 'k', value: 3 }],
          data: [{ name: 't', values: [{ v: 1 }, { v: 2 }], transform: [{ type: 'formula', as: 'w', expr: 'datum.v * k' }] }],
          scales: [{ name: 'y', type: 'linear', domain: { data: 't', field: 'w' }, range: 'height' }],
          marks: [{ type: 'symbol', from: { data: 't' }, encode: { enter: { y: { scale: 'y', field: 'w' }, x: { signal: 'width / 2' } } } }],
        },
        'vega',
      );
      expect(vega).toContain('role-mark');
    } finally {
      Object.defineProperty(globalThis, 'Function', { configurable: true, writable: true, value: original });
    }
  });

  it('an expression that reaches for globals does not get them', async () => {
    const hostile = [
      'window.location',
      'constructor.constructor("return 1")()',
      '[].constructor.constructor("return globalThis")()',
      'this.constructor',
      'eval("1")',
      'Function("return 1")()',
      'globalThis',
      'document.cookie',
      'fetch("https://evil.example/")',
    ];
    for (const expr of hostile) {
      const spec = {
        data: { values: [{ a: 1 }] },
        transform: [{ calculate: expr, as: 'b' }],
        mark: 'point',
        encoding: { x: { field: 'a', type: 'quantitative' }, y: { field: 'b', type: 'quantitative' } },
      };
      await expect(render(spec), expr).rejects.toThrow();
    }
  });
});

describe('loading is refused', () => {
  it('the loader rejects load, http and file, and gives sanitize no URL', async () => {
    const loader = refusingLoader() as unknown as Record<string, (...args: unknown[]) => Promise<unknown>>;
    await expect(loader['load']?.('https://evil.example/x.csv')).rejects.toThrow(LOAD_REFUSED);
    await expect(loader['http']?.('https://evil.example/x.csv')).rejects.toThrow(LOAD_REFUSED);
    await expect(loader['file']?.('C:/secret.csv')).rejects.toThrow(LOAD_REFUSED);
    await expect(loader['sanitize']?.('https://evil.example/x')).resolves.toEqual({ href: null });
  });

  it('makes no network request for data.url, image marks or href encodings (fetch is never called)', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockRejectedValue(new Error('network used'));
    try {
      await expect(render({ data: { url: 'https://evil.example/data.json' }, mark: 'bar', encoding: { x: { field: 'a', type: 'nominal' } } })).rejects.toThrow(/cannot load data/);
      await expect(
        render({ width: 10, height: 10, data: [{ name: 'd', url: 'data:text/csv,a%0A1', format: { type: 'csv' } }], marks: [] }, 'vega'),
      ).rejects.toThrow(/cannot load data/);
      await expect(render({ width: 10, height: 10, data: [{ name: 'd', url: 'file:///C:/Windows/win.ini', format: { type: 'csv' } }], marks: [] }, 'vega')).rejects.toThrow(
        /cannot load data/,
      );
      const svg = await render(BAR_VEGA, 'vega'); // has an image mark with a remote URL and an href encoding
      expect(svg).not.toContain('evil.example');
      expect(svg).not.toMatch(/href="[^"]/); // an image mark keeps an empty xlink:href at most
      expect(fetchSpy).not.toHaveBeenCalled();
    } finally {
      fetchSpy.mockRestore();
    }
  });
});

describe('invalid and hostile specs', () => {
  it.each([
    ['empty', '', /empty/],
    ['not JSON', '{ nope', /not valid JSON/],
    ['an array', '[1,2]', /JSON object/],
    ['a number', '5', /JSON object/],
    ['an object Vega-Lite does not understand', '{"mark":"nonsense-mark"}', /./],
    ['a Vega spec without marks being fine but a bad scale type', '{"scales":[{"name":"x","type":"nope"}],"marks":[]}', /./],
  ])('%s is an error with a message', async (_name, source, message) => {
    await expect(render(source, source.includes('scales') ? 'vega' : 'vega-lite')).rejects.toThrow(message);
  });

  it('refuses a __proto__ key', async () => {
    await expect(render('{"__proto__":{"polluted":true},"mark":"bar"}')).rejects.toThrow(/__proto__/);
    expect(({} as Record<string, unknown>)['polluted']).toBeUndefined();
  });

  it('refuses a spec over the size limit', async () => {
    await expect(render(`{"description":"${'x'.repeat(MAX_SPEC_CHARS)}"}`)).rejects.toThrow(/larger than/);
  });

  it('accepts a leading byte order mark', async () => {
    expect(await render(`\uFEFF${stringify(BAR_VEGA_LITE)}`)).toContain('<svg');
  });

  it('puts markup in titles and data into escaped text, never into elements', async () => {
    const svg = await render({
      data: { values: [{ a: '<script>window.__pwned=1</script>', b: 1 }] },
      mark: 'bar',
      encoding: { x: { field: 'a', type: 'nominal', title: '"><img src=x onerror=alert(1)>' }, y: { field: 'b', type: 'quantitative' } },
      title: '</text><script>alert(1)</script>',
    });
    expect(svg).not.toContain('<script');
    expect(svg).not.toContain('<img');
    expect(svg).toContain('&lt;');
  });
});
