// Chart data URL rules and the per-render reader (folio-7aq.20, ADR 0310), and real Vega and Vega-Lite renders that
// read their data through a loader: relative files resolve against the document folder only, remote data only when
// the document allows remote content, every other scheme refused, nothing fetched by Vega itself.
import { describe, expect, it, vi } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { createDataReader, decideDataUrl } from '../../../src/render/chartData';
import { type ChartTheme, chartLoader, renderChartSvg } from '../../../src/render/vegaRender';
import { stringify } from './vegaSpecs';

const BASE = 'https://doc-0123456789abcdef.folio.invalid/';
const SAVED: ContentPolicy = { resourceBase: BASE, remoteAllowed: false };
const REMOTE: ContentPolicy = { resourceBase: BASE, remoteAllowed: true };
const UNTITLED: ContentPolicy = { remoteAllowed: false };
const LIGHT: ChartTheme = { scheme: 'light', fg: '#1f2328', muted: '#59636e', border: '#d1d9e0', font: 'sans-serif' };
const CSV = 'Name,Horsepower,Miles_per_Gallon\nA,130,18\nB,165,15\nC,88,27\n';

describe('decideDataUrl', () => {
  it.each([
    ['data.csv', 'data.csv'],
    ['data/cars.csv', 'data/cars.csv'],
    ['./data/cars.csv', 'data/cars.csv'],
    ['sub/../data/cars.json', 'data/cars.json'],
    ['data/my cars.TSV', 'data/my%20cars.TSV'],
    ['data/cars.csv?v=2#x', 'data/cars.csv'],
    ['maps/world.topojson', 'maps/world.topojson'],
    ['maps/areas.geojson', 'maps/areas.geojson'],
  ])('a relative path %s is a file of the document folder (%s)', (url, path) => {
    expect(decideDataUrl(url, SAVED)).toEqual({ kind: 'document', path });
  });

  it.each([
    '../x.csv',
    '../../x.csv',
    'data/../../x.csv',
    '%2e%2e/x.csv',
    '.%2e/x.csv',
    '..%2fx.csv',
    '..%5cx.csv',
    '..\\x.csv',
    'data\\..\\..\\x.csv',
    '/x.csv',
    '/C:/Windows/x.csv',
    'x.csv%00.csv',
  ])('%s climbs out or is absolute and is refused', (url) => {
    const decision = decideDataUrl(url, SAVED);
    expect(decision.kind).toBe('refused');
  });

  it.each(['data/notes.md', 'data/script.js', 'data', 'data/', '', '   '])('%s is not a data file and is refused', (url) => {
    expect(decideDataUrl(url, SAVED).kind).toBe('refused');
  });

  it('a relative path of an untitled document (no folder) is refused', () => {
    expect(decideDataUrl('data.csv', UNTITLED)).toEqual({ kind: 'refused', reason: expect.stringMatching(/save the document/) as unknown });
    expect(decideDataUrl('data.csv', { resourceBase: 'https://evil.example/', remoteAllowed: true }).kind).toBe('refused');
  });

  it.each(['https://example.com/data.csv', 'http://example.com/d.json', '//example.com/x.csv', 'HTTPS://EXAMPLE.COM/x'])(
    'remote %s is refused unless remote content is allowed, then passed on',
    (url) => {
      expect(decideDataUrl(url, SAVED)).toEqual({ kind: 'refused', reason: 'remote content is blocked for this document' });
      expect(decideDataUrl(url, UNTITLED).kind).toBe('refused');
      expect(decideDataUrl(url, REMOTE).kind).toBe('remote');
    },
  );

  it.each([
    'javascript:alert(1)',
    'java\nscript:alert(1)',
    ' javascript:alert(1)',
    'JaVaScRiPt:alert(1)',
    'data:text/csv,a%0A1',
    'data:application/json,[1]',
    'file:///C:/Windows/win.ini',
    'file://server/share/x.csv',
    'blob:https://app.folio.invalid/x',
    'vbscript:x',
    'ftp://example.com/x.csv',
    'C:/Windows/x.csv',
    'C:\\Windows\\x.csv',
  ])('%s is refused even with remote content allowed', (url) => {
    expect(decideDataUrl(url, REMOTE).kind).toBe('refused');
  });

  it.each([
    'https://user:pw@example.com/x.csv',
    'https://app.folio.invalid/assets/x.json',
    `${BASE}x.csv`,
    'https://doc-ffffffffffffffff.folio.invalid/x.csv',
  ])('%s (credentials or a Folio host) is refused even with remote content allowed', (url) => {
    expect(decideDataUrl(url, REMOTE).kind).toBe('refused');
  });
});

describe('createDataReader', () => {
  it('sends the folder-relative path to the host and returns its text', async () => {
    const request = vi.fn((url: string) => Promise.resolve(`text of ${url}`));
    const reader = createDataReader(SAVED, request);
    expect(reader.used).toBe(false);
    await expect(reader.read('./data/my cars.csv')).resolves.toBe('text of data/my%20cars.csv');
    expect(reader.used).toBe(true);
  });

  it('refuses before asking the host, with a reader-facing message', async () => {
    const request = vi.fn(() => Promise.resolve('x'));
    const reader = createDataReader(SAVED, request);
    await expect(reader.read('../secret.csv')).rejects.toThrow(/^Folio cannot load data from \.\.\/secret\.csv: the file is outside/);
    await expect(reader.read('https://example.com/x.csv')).rejects.toThrow(/remote content is blocked/);
    await expect(reader.read('javascript:alert(1)')).rejects.toThrow(/cannot load data/);
    expect(request).not.toHaveBeenCalled();
    expect(reader.used).toBe(true);
  });

  it("passes the host's refusal on", async () => {
    const reader = createDataReader(SAVED, () => Promise.reject(new Error('no such file next to the document')));
    await expect(reader.read('data/missing.csv')).rejects.toThrow('Folio cannot load data from data/missing.csv: no such file next to the document.');
  });

  it('without a host every read is refused', async () => {
    await expect(createDataReader(SAVED, undefined).read('data.csv')).rejects.toThrow(/no host/);
  });

  it('loads remote data only when allowed, and never after a local file was read in the same render', async () => {
    const request = vi.fn((url: string) => Promise.resolve(url));
    const remoteFirst = createDataReader(REMOTE, request);
    await expect(remoteFirst.read('https://example.com/a.csv')).resolves.toBe('https://example.com/a.csv');
    await expect(remoteFirst.read('data.csv')).resolves.toBe('data.csv');
    await expect(remoteFirst.read('https://example.com/a.csv?leak=secret')).rejects.toThrow(/cannot also load remote data/);
    expect(request).toHaveBeenCalledTimes(2);
    // A new render starts clean.
    await expect(createDataReader(REMOTE, request).read('https://example.com/a.csv')).resolves.toBe('https://example.com/a.csv');
  });
});

describe('charts read data through the loader only', () => {
  const scatter = (url: string): string =>
    stringify({
      width: 100,
      height: 80,
      data: { url },
      mark: 'point',
      encoding: { x: { field: 'Horsepower', type: 'quantitative' }, y: { field: 'Miles_per_Gallon', type: 'quantitative' } },
    });

  it('a Vega-Lite chart with a relative CSV renders its points (and Vega fetches nothing itself)', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockRejectedValue(new Error('network used'));
    try {
      const reader = createDataReader(SAVED, (url) => (url === 'data/cars.csv' ? Promise.resolve(CSV) : Promise.reject(new Error('no such file'))));
      const svg = await renderChartSvg({ language: 'vega-lite', source: scatter('data/cars.csv'), theme: LIGHT }, (url) => reader.read(url));
      expect(svg.startsWith('<svg')).toBe(true);
      expect(svg).toContain('Horsepower');
      expect((svg.match(/role-mark|<path/g) ?? []).length).toBeGreaterThan(0);
      expect(fetchSpy).not.toHaveBeenCalled();
    } finally {
      fetchSpy.mockRestore();
    }
  });

  it('a Vega spec reads JSON and TSV through the loader', async () => {
    const files: Record<string, string> = { 'a.json': '[{"k":"x","v":4},{"k":"y","v":9}]', 'b.tsv': 'k\tv\nz\t3\n' };
    const load = (url: string): Promise<string> => createDataReader(SAVED, (p) => Promise.resolve(files[p] ?? '')).read(url);
    const spec = {
      width: 50,
      height: 50,
      data: [
        { name: 'a', url: 'a.json' },
        { name: 'b', url: 'b.tsv', format: { type: 'tsv', parse: 'auto' } },
      ],
      marks: [
        { type: 'text', from: { data: 'a' }, encode: { enter: { text: { field: 'k' } } } },
        { type: 'text', from: { data: 'b' }, encode: { enter: { text: { field: 'k' } } } },
      ],
    };
    const svg = await renderChartSvg({ language: 'vega', source: stringify(spec), theme: LIGHT }, load);
    for (const k of ['>x<', '>y<', '>z<']) expect(svg).toContain(k);
  });

  it('a refused or failing load is the chart error, with the reason', async () => {
    const load = (url: string): Promise<string> => createDataReader(SAVED, () => Promise.reject(new Error('no such file next to the document'))).read(url);
    await expect(renderChartSvg({ language: 'vega-lite', source: scatter('../x.csv'), theme: LIGHT }, load)).rejects.toThrow(
      /Folio cannot load data from \.\.\/x\.csv: the file is outside/,
    );
    await expect(renderChartSvg({ language: 'vega-lite', source: scatter('data/missing.csv'), theme: LIGHT }, load)).rejects.toThrow(
      /no such file next to the document/,
    );
    await expect(renderChartSvg({ language: 'vega-lite', source: scatter('https://example.com/x.csv'), theme: LIGHT }, load)).rejects.toThrow(
      /remote content is blocked/,
    );
  });

  it('data that does not parse is an error, not a silently empty chart', async () => {
    const load = (): Promise<string> => Promise.resolve('{ not json');
    await expect(renderChartSvg({ language: 'vega-lite', source: scatter('data/x.json'), theme: LIGHT }, load)).rejects.toThrow(/could not read the chart data/);
  });

  it('a computed (signal) URL goes through the same reader', async () => {
    const seen: string[] = [];
    const reader = createDataReader(SAVED, (p) => {
      seen.push(p);
      return Promise.resolve(CSV);
    });
    const spec = {
      width: 10,
      height: 10,
      signals: [{ name: 'file', value: '../secret.csv' }],
      data: [{ name: 'd', url: { signal: 'file' }, format: { type: 'csv' } }],
      marks: [],
    };
    await expect(renderChartSvg({ language: 'vega', source: stringify(spec), theme: LIGHT }, (u) => reader.read(u))).rejects.toThrow(/outside/);
    expect(seen).toEqual([]);
  });

  it('the loader never offers binary responses, http or file, and sanitize gives no URL', async () => {
    const loader = chartLoader(() => Promise.resolve('x')) as unknown as Record<string, (...args: unknown[]) => Promise<unknown>>;
    await expect(loader['load']?.('data.arrow', { response: 'arraybuffer' })).rejects.toThrow(/only text formats/);
    await expect(loader['load']?.('data.csv', { response: 'text' })).resolves.toBe('x');
    await expect(loader['load']?.('data.json', { response: 'json' })).resolves.toBe('x');
    await expect(loader['http']?.('https://example.com/x')).rejects.toThrow(/cannot load data/);
    await expect(loader['file']?.('C:/x.csv')).rejects.toThrow(/cannot load data/);
    await expect(loader['sanitize']?.('https://example.com/x')).resolves.toEqual({ href: null });
  });
});
