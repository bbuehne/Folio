/**
 * Mermaid's configuration (folio-7aq.7, ADR 0292): which keys a document may set through `%%{init}%%` directives and
 * front matter, and that Folio's security keys always win. DOM-free (node environment).
 */
import { describe, expect, it } from 'vitest';
import {
  DEFAULT_PALETTES,
  filterDocumentConfig,
  MAX_MERMAID_SOURCE,
  MermaidSourceError,
  mermaidSiteConfig,
  normalizePalette,
  paletteKey,
  prepareMermaidSource,
  SECURE_KEYS,
  themeVariables,
} from '../../../src/render/mermaidConfig';

const light = DEFAULT_PALETTES.light;

describe('prepareMermaidSource: init directives', () => {
  it('removes every directive and keeps the diagram text', () => {
    const p = prepareMermaidSource('%%{init: {"flowchart": {"curve": "linear"}}}%%\nflowchart TD\n  A --> B');
    expect(p.text).toBe('\nflowchart TD\n  A --> B');
    expect(p.config).toEqual({ flowchart: { curve: 'linear' } });
  });

  it.each([
    ['securityLevel loose', `%%{init: {"securityLevel": "loose"}}%%`],
    ['securityLevel with single quotes', `%%{init: {'securityLevel': 'loose'}}%%`],
    ['initialize alias', `%%{initialize: {"securityLevel": "antiscript"}}%%`],
    ['secure list emptied', `%%{init: {"secure": []}}%%`],
    ['htmlLabels on', `%%{init: {"htmlLabels": true, "flowchart": {"htmlLabels": true}}}%%`],
    ['themeCSS', `%%{init: {"themeCSS": "* { background: url(https://evil.test/x.png) }"}}%%`],
    ['fontFamily url', `%%{init: {"fontFamily": "x;background:url(https://evil.test/)"}}%%`],
    ['theme variables', `%%{init: {"theme": "dark", "themeVariables": {"primaryColor": "url(https://evil.test/)"}}}%%`],
    ['dompurifyConfig', `%%{init: {"dompurifyConfig": {"ADD_TAGS": ["script"]}}}%%`],
    ['elk layout', `%%{init: {"layout": "elk"}}%%`],
    ['startOnLoad and maxTextSize', `%%{init: {"startOnLoad": true, "maxTextSize": 99999999, "maxEdges": 99999}}%%`],
    ['legacy math', `%%{init: {"legacyMathML": true, "forceLegacyMathML": true}}%%`],
    ['prototype pollution', `%%{init: {"__proto__": {"securityLevel": "loose"}, "constructor": {"prototype": {"x": 1}}}}%%`],
  ])('drops %s', (_name, directive) => {
    const p = prepareMermaidSource(`${directive}\nflowchart TD\n  A --> B`);
    expect(p.text).not.toContain('%%{');
    expect(p.config).toEqual({});
    const site = mermaidSiteConfig(light, p.config);
    expect(site['securityLevel']).toBe('strict');
    expect(site['htmlLabels']).toBe(false);
    expect(site['layout']).toBe('dagre');
    expect(site['startOnLoad']).toBe(false);
    expect(site['maxTextSize']).toBe(MAX_MERMAID_SOURCE);
    expect(site).not.toHaveProperty('themeCSS');
    expect(site).not.toHaveProperty('dompurifyConfig');
    expect(Object.getPrototypeOf(site)).toBe(Object.prototype);
    expect(({} as Record<string, unknown>)['securityLevel']).toBeUndefined();
  });

  it('removes directives nested to rebuild one after removal', () => {
    const p = prepareMermaidSource('%%{in%%{x}%%it: {"securityLevel": "loose"}}%%\nflowchart TD\nA-->B');
    expect(p.text).not.toMatch(/%%\{/);
    expect(mermaidSiteConfig(light, p.config)['securityLevel']).toBe('strict');
  });

  it('reads wrap', () => {
    expect(prepareMermaidSource('%%{wrap}%%\nsequenceDiagram\nA->>B: hi').config).toEqual({ wrap: true });
  });

  it('ignores an init it cannot parse (as Mermaid does)', () => {
    const p = prepareMermaidSource('%%{init: {not json}}%%\nflowchart TD\nA-->B');
    expect(p.config).toEqual({});
    expect(p.text).toBe('\nflowchart TD\nA-->B');
  });

  it('refuses a source over the limit', () => {
    expect(() => prepareMermaidSource(`flowchart TD\n${'A-->B\n'.repeat(MAX_MERMAID_SOURCE / 4)}`)).toThrow(MermaidSourceError);
  });
});

describe('prepareMermaidSource: front matter', () => {
  it('keeps title, filters config and keeps the line count', () => {
    const src = '---\ntitle: Hello\nconfig:\n  securityLevel: loose\n  themeCSS: "x"\n  look: handDrawn\n  flowchart:\n    curve: basis\n---\nflowchart TD\n  A --> B';
    const p = prepareMermaidSource(src);
    expect(p.config).toEqual({ look: 'handDrawn', flowchart: { curve: 'basis' } });
    expect(p.text).toContain('title: Hello');
    expect(p.text).not.toContain('securityLevel');
    expect(p.text).not.toContain('config');
    expect(p.text.split('\n').length).toBe(src.split('\n').length);
    expect(p.text.endsWith('flowchart TD\n  A --> B')).toBe(true);
  });

  it('refuses YAML aliases (billion laughs) and invalid YAML', () => {
    expect(() => prepareMermaidSource('---\na: &a [1,2]\nb: [*a, *a]\n---\nflowchart TD\nA-->B')).toThrow(MermaidSourceError);
    expect(() => prepareMermaidSource('---\n: : :\n  - [\n---\nflowchart TD\nA-->B')).toThrow(MermaidSourceError);
  });

  it('does not let a title break out of its line', () => {
    const p = prepareMermaidSource('---\ntitle: "x\\n---\\nconfig:\\n  securityLevel: loose"\n---\nflowchart TD\nA-->B');
    expect(p.config).toEqual({});
    // The title is re-serialized as one YAML scalar: the line break stays escaped inside it.
    expect(p.text.split('\n')[1]).toMatch(/^title: /);
    expect(p.text.split('\n').filter((l) => l === '---').length).toBe(2);
  });
});

describe('filterDocumentConfig', () => {
  it('keeps layout, look and section options', () => {
    expect(filterDocumentConfig({ layout: 'cose-bilkent', look: 'neo', fontSize: 14, sequence: { mirrorActors: false, actorMargin: 60 }, gantt: { dateFormat: '%Y-%m-%d' } })).toEqual({
      layout: 'cose-bilkent',
      look: 'neo',
      fontSize: 14,
      sequence: { mirrorActors: false, actorMargin: 60 },
      gantt: { dateFormat: '%Y-%m-%d' },
    });
  });

  it('drops denied keys at every depth and unknown sections', () => {
    expect(
      filterDocumentConfig({
        flowchart: { htmlLabels: true, curve: 'linear', nodeStyle: 'x', iconUrl: 'x', nested: { clickCallback: 'x', deep: { deeper: { deepest: 1 } } } },
        unknownSection: { a: 1 },
        themeVariables: { primaryColor: '#f00' },
        sequence: { messageFontFamily: 'x', noteFontFamily: 'y', actorFontWeight: 'bold' },
      }),
    ).toEqual({ flowchart: { curve: 'linear' }, sequence: { actorFontWeight: 'bold' } }); // too deep, then empty: gone
  });

  it('drops dangerous values', () => {
    expect(filterDocumentConfig({ pie: { textPosition: 'url(x)', a: 'javascript:alert(1)', b: 'data:text/html,x', c: 'x'.repeat(101), d: 1e9, e: '<b>', f: 0.5 } })).toEqual({ pie: { f: 0.5 } });
  });

  it('refuses layouts that are not bundled', () => {
    expect(filterDocumentConfig({ layout: 'elk' })).toEqual({});
    expect(filterDocumentConfig({ flowchart: { layout: 'elk.stress' } })).toEqual({});
  });
});

describe('mermaidSiteConfig', () => {
  it('puts every Folio security key last, whatever the document says', () => {
    const site = mermaidSiteConfig(light, { securityLevel: 'loose', htmlLabels: true, theme: 'dark', flowchart: { htmlLabels: true } });
    expect(site['securityLevel']).toBe('strict');
    expect(site['htmlLabels']).toBe(false);
    expect(site['theme']).toBe('base');
    expect(site['suppressErrorRendering']).toBe(true);
    expect((site['flowchart'] as Record<string, unknown>)['htmlLabels']).toBeUndefined();
    expect(site['secure']).toEqual(SECURE_KEYS);
    for (const key of ['securityLevel', 'secure', 'startOnLoad', 'maxTextSize', 'htmlLabels', 'themeCSS', 'fontFamily', 'dompurifyConfig']) expect(SECURE_KEYS).toContain(key);
  });
});

describe('palette', () => {
  it('takes only colours and font stacks it can check, else the defaults', () => {
    const p = normalizePalette('dark', { bg: '#101010', fg: 'url(https://evil.test/)', font: 'Segoe UI, sans-serif', link: 'red;x' });
    expect(p.bg).toBe('#101010');
    expect(p.fg).toBe(DEFAULT_PALETTES.dark.fg);
    expect(p.link).toBe(DEFAULT_PALETTES.dark.link);
    expect(p.font).toBe('Segoe UI, sans-serif');
    expect(normalizePalette('light', { font: 'x;background:url(y)' }).font).toBe(DEFAULT_PALETTES.light.font);
  });

  it('gives each theme a different key and different variables', () => {
    const keys = new Set([paletteKey(DEFAULT_PALETTES.light), paletteKey(DEFAULT_PALETTES.dark), paletteKey(DEFAULT_PALETTES.highContrast)]);
    expect(keys.size).toBe(3);
    expect(themeVariables(DEFAULT_PALETTES.light)['primaryTextColor']).not.toBe(themeVariables(DEFAULT_PALETTES.dark)['primaryTextColor']);
    for (const value of Object.values(themeVariables(DEFAULT_PALETTES.highContrast))) {
      if (typeof value === 'string') expect(value).not.toMatch(/url\(|;|\\/);
    }
  });
});
