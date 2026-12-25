/**
 * Mermaid's configuration (folio-7aq.7, ADR 0292): which keys a document may set through `%%{init}%%` directives and
 * front matter, and that Folio's security keys always win. DOM-free (node environment).
 */
import mermaid from 'mermaid';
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

describe('what Mermaid itself still reads from a prepared source', () => {
  // The real Mermaid, told that `fontSize` is a key the text may not set: it warns when it finds one. The raw source must
  // make it warn (so the form is one Mermaid reads) and the prepared source must not (so Folio took it out).
  const readsConfig = async (text: string): Promise<boolean> => {
    mermaid.initialize({ securityLevel: 'strict', secure: ['fontSize'] });
    return (await mermaid.render('t', text)).warnings.some((w) => w.code === 'CONFIG_SECURE_KEY');
  };
  const block = '---\nconfig:\n  fontSize: 40\n---\n';
  const flow = 'flowchart LR\nA-->B';

  it.each([
    ['front matter', `${block}${flow}`],
    ['front matter after a byte order mark', `\uFEFF${block}${flow}`],
    ['front matter after blank lines', `\n  \n${block}${flow}`],
    ['front matter after a comment', `%% note\n${block}${flow}`],
    ['front matter after a directive', `%%{wrap}%%\n${block}${flow}`],
    ['indented front matter', `  ---\n  config:\n    fontSize: 40\n  ---\n  ${flow}`],
    ['front matter with CRLF', `${block}${flow}`.replaceAll('\n', '\r\n')],
    ['front matter with CR', `${block}${flow}`.replaceAll('\n', '\r')],
    ['a directive', `%%{init: {"fontSize": 40}}%%\n${flow}`],
    ['a directive over several lines', `%%{init:\n{'fontSize': 40}\n}%%\n${flow}`],
    ['a directive inside the diagram', `flowchart LR\n%%{initialize: {"fontSize": 40}}%%\nA-->B`],
  ])('%s', async (_name, source) => {
    expect(await readsConfig(source)).toBe(true);
    const prepared = prepareMermaidSource(source);
    expect(await readsConfig(prepared.text)).toBe(false);
    expect(prepared.config).toMatchObject({ fontSize: 40 });
    expect(prepared.text.split('\n').length).toBe(source.split(/\r\n?|\n/).length);
  });

  it.each([
    ['a second block after one without a title', `---\nconfig: {}\n---\n${block}${flow}`],
    ['a block uncovered by a removed directive', `%%{init:\n{}\n}%%\n${block}${flow}`],
  ])('refuses %s', (_name, source) => {
    expect(() => prepareMermaidSource(source)).toThrow(MermaidSourceError);
  });
});

describe('filterDocumentConfig', () => {
  it('keeps layout, look and section options', () => {
    expect(filterDocumentConfig({ layout: 'cose-bilkent', look: 'handDrawn', fontSize: 14, sequence: { mirrorActors: false, actorMargin: 60 }, gantt: { dateFormat: '%Y-%m-%d' } })).toEqual({
      layout: 'cose-bilkent',
      look: 'handDrawn',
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

  it('drops the neo look, which Mermaid 13 made part of its themes', () => {
    expect(filterDocumentConfig({ look: 'neo' })).toEqual({});
  });

  it('refuses layouts that are not bundled', () => {
    expect(filterDocumentConfig({ layout: 'elk' })).toEqual({});
    expect(filterDocumentConfig({ flowchart: { layout: 'elk.stress' } })).toEqual({});
  });
});

describe('mermaidSiteConfig', () => {
  it('lays a Gantt chart out for the width of the block, unless the document sets its own', () => {
    expect(mermaidSiteConfig(light, {}, 700)['gantt']).toEqual({ useWidth: 700 });
    expect(mermaidSiteConfig(light, { gantt: { barHeight: 30 } }, 700)['gantt']).toEqual({ useWidth: 700, barHeight: 30 });
    expect(mermaidSiteConfig(light, { gantt: { useWidth: 900 } }, 700)['gantt']).toEqual({ useWidth: 900 });
    expect(mermaidSiteConfig(light)).not.toHaveProperty('gantt');
  });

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
    const keys = new Set(Object.values(DEFAULT_PALETTES).map(paletteKey));
    expect(keys.size).toBe(4);
    expect(themeVariables(DEFAULT_PALETTES.light)['primaryTextColor']).not.toBe(themeVariables(DEFAULT_PALETTES.dark)['primaryTextColor']);
    for (const value of Object.values(themeVariables(DEFAULT_PALETTES.highContrast))) {
      if (typeof value === 'string') expect(value).not.toMatch(/url\(|;|\\/);
    }
  });
});
