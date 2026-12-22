// @vitest-environment jsdom
// Self-contained HTML export on the page (folio-u6y.2, ADR 0600 to 0602): the off-screen render, the content cleanup,
// image tokens, inlined styles and fonts, Vega as inline SVG, sanitization kept (the XSS corpus through the whole
// export), no script, the refusals, and the live page left as it was. jsdom, not happy-dom: DOMPurify refuses to
// sanitize in place under happy-dom 21 (see tests/unit/render/patch.test.ts).
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { BridgeRequestError } from '../../../src/bridge/client';
import type { ContentPolicy, ExportHtmlResult } from '../../../src/bridge/protocol';
import { EXPORT_CSP, KATEX_FONT_NOTICE } from '../../../src/export/document';
import { EXPORT_BLOCKS_BY_MS, HtmlExporter, type ExportSource, type HtmlExporterOptions } from '../../../src/export/exporter';
import type { PageBlockRenderer } from '../../../src/render/asyncBlockHost';
import type { RenderBackend } from '../../../src/render/preview';
import { RenderTimeoutError } from '../../../src/render/renderLimit';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { themeAt } from '../../../src/render/themeAt';
import { VegaBlocks } from '../../../src/render/vega';
import { renderChartSvg } from '../../../src/render/vegaRender';
import { fromDom, violations } from '../render/xssChecks';
import { XSS_CORPUS } from '../render/xssCorpus';

const BASE = 'https://doc-0123456789abcdef.folio.invalid/';
const LOCAL: ContentPolicy = { resourceBase: BASE, remoteAllowed: false };
const REMOTE_OK: ContentPolicy = { resourceBase: BASE, remoteAllowed: true };
const NONCE = '0123456789abcdef0123456789abcdef';
const FONT_URL = 'https://app.folio.invalid/assets/KaTeX_Main-Regular-x.woff2';
const FONT_DATA = 'data:font/woff2;base64,d09GMgABAAAAA==';
const STYLES = {
  base: ['.folio-markdown { color: var(--folio-md-fg); }', '.markdown-alert { mask: url("data:image/svg+xml,%3Csvg%3E%3C/svg%3E"); }'],
  katex: `@font-face{font-family:KaTeX_Main;src:url(${FONT_URL}) format("woff2")}.katex{font:1.21em KaTeX_Main}`,
};

const VEGA_LITE = JSON.stringify({
  $schema: 'https://vega.github.io/schema/vega-lite/v6.json',
  data: { values: [{ a: 'A', b: 3 }, { a: 'B', b: 5 }] },
  mark: 'bar',
  encoding: { x: { field: 'a', type: 'nominal' }, y: { field: 'b', type: 'quantitative' } },
});

let renderer: MarkdownRenderer;
beforeAll(() => {
  renderer = new MarkdownRenderer();
  // jsdom has no canvas: Vega falls back to estimated text widths (and jsdom would log "not implemented").
  Object.defineProperty(HTMLCanvasElement.prototype, 'getContext', { configurable: true, value: () => null });
});

function backend(): RenderBackend & { disposed: boolean } {
  const b = {
    disposed: false,
    render: (request: Parameters<RenderBackend['render']>[0]) => renderer.renderAsync(request),
    dispose: () => {
      b.disposed = true;
    },
  };
  return b;
}

function vegaRenderer(): PageBlockRenderer {
  return new VegaBlocks({
    root: document.body,
    backend: { render: (request) => renderChartSvg(request), dispose: () => undefined },
  }).renderer();
}

function exporter(overrides: Partial<HtmlExporterOptions> = {}): HtmlExporter {
  return new HtmlExporter({
    document,
    createBackend: backend,
    renderers: [vegaRenderer()],
    styles: () => Promise.resolve(STYLES),
    loadFont: () => Promise.resolve(FONT_DATA),
    userCss: () => '',
    thresholdBytes: () => 5 * 1024 * 1024,
    nonce: () => NONCE,
    ...overrides,
  });
}

function source(text: string, policy: ContentPolicy = LOCAL, languageId = 'markdown'): ExportSource {
  return { docId: 'd1', displayName: 'notes & <draft>.md', languageId, version: 7, text, policy };
}

/** The exported file as a document (parsed the way a browser would). */
function parse(result: ExportHtmlResult): Document {
  return new DOMParser().parseFromString(result.html, 'text/html');
}

function article(doc: Document): Element {
  const el = doc.querySelector('body > article.folio-markdown');
  if (el === null) throw new Error('The export has no article.');
  return el;
}

const DOC = [
  '# Title',
  '',
  'See [the section](#section-two) and [web](https://example.com/x).',
  '',
  '![local](images/a.png) ![inline](data:image/png;base64,iVBORw0KGgo=) ![far](https://images.example.test/r.png)',
  '',
  'Math $x^2 + 1$ inline.',
  '',
  '```ts',
  'const answer: number = 42;',
  '```',
  '',
  '```vega-lite',
  VEGA_LITE,
  '```',
  '',
  '- [x] done',
  '',
  '## Section two',
  '',
].join('\n');

describe('HtmlExporter', () => {
  it('writes one file: doctype, CSP, title, theme, inlined styles and fonts, no script', async () => {
    document.documentElement.setAttribute('data-folio-theme', 'dark');
    const loadFont = vi.fn(() => Promise.resolve(FONT_DATA));
    const result = await exporter({ loadFont }).export(source(DOC));
    document.documentElement.removeAttribute('data-folio-theme');

    expect(result.html.startsWith('<!DOCTYPE html>\n')).toBe(true);
    expect(result.version).toBe(7);
    expect(result.blockErrors).toBe(0);
    expect(result.html).not.toMatch(/<script/i);
    const doc = parse(result);
    expect(doc.querySelector('meta[http-equiv="Content-Security-Policy"]')?.getAttribute('content')).toBe(EXPORT_CSP);
    expect(doc.title).toBe('notes & <draft>.md');
    expect(doc.documentElement.getAttribute('data-folio-theme')).toBe('dark');
    expect(doc.body.className).toBe('folio-pane-preview folio-export');

    // KaTeX's fonts are embedded once, and nothing in the stylesheet points anywhere but data:.
    expect(loadFont).toHaveBeenCalledTimes(1);
    expect(loadFont).toHaveBeenCalledWith(FONT_URL);
    const css = doc.querySelector('head > style')?.textContent ?? '';
    expect(css).toContain(`url("${FONT_DATA}")`);
    expect(css).not.toContain(FONT_URL);
    expect(css).toContain('.folio-markdown { color: var(--folio-md-fg); }');
    expect(result.html).toContain(KATEX_FONT_NOTICE);
  });

  describe('a theme asked for by the host (folio-pq3, ADR 0614)', () => {
    const CHART = ['```vega-lite', VEGA_LITE, '```', ''].join('\n');

    /** A renderer that records what it sees at mount: the theme in force at the block and the stage's own attribute. */
    function probe(seen: string[]): PageBlockRenderer {
      return {
        kind: 'mermaid',
        mount: (el) => {
          seen.push(`${themeAt(el)}|${el.closest('.folio-export-stage')?.getAttribute('data-folio-theme') ?? 'none'}`);
          return Promise.resolve();
        },
      };
    }

    function chartSvg(result: ExportHtmlResult): string {
      const chart = article(parse(result)).querySelector('.folio-vega');
      return `${chart?.getAttribute('data-folio-vega-theme') ?? ''}\n${chart?.querySelector('svg')?.outerHTML ?? ''}`;
    }

    it('writes the file in that theme and draws its blocks in it while the page shows another', async () => {
      document.documentElement.setAttribute('data-folio-theme', 'dark');
      try {
        const seen: string[] = [];
        const result = await exporter({ renderers: [vegaRenderer(), probe(seen)] }).export({ ...source(`${CHART}\n\`\`\`mermaid\ngraph TD; A-->B\n\`\`\`\n`), theme: 'light' });

        const doc = parse(result);
        expect(doc.documentElement.getAttribute('data-folio-theme')).toBe('light');
        expect(doc.querySelector('meta[name="color-scheme"]')?.getAttribute('content')).toBe('light');
        expect(seen).toEqual(['light|light']);
        expect(article(doc).querySelector('.folio-vega')?.getAttribute('data-folio-vega-theme')).toBe('light');
        expect(document.documentElement.getAttribute('data-folio-theme')).toBe('dark'); // the page is untouched
        expect(document.querySelector('.folio-export-stage')).toBeNull();
      } finally {
        document.documentElement.removeAttribute('data-folio-theme');
      }
    });

    it('without one, keeps the page theme (as before the field existed)', async () => {
      document.documentElement.setAttribute('data-folio-theme', 'highContrast');
      try {
        const seen: string[] = [];
        const result = await exporter({ renderers: [probe(seen)] }).export(source('```mermaid\ngraph TD; A-->B\n```\n'));

        expect(parse(result).documentElement.getAttribute('data-folio-theme')).toBe('highContrast');
        expect(seen).toEqual(['highContrast|highContrast']);
      } finally {
        document.documentElement.removeAttribute('data-folio-theme');
      }
    });

    it('draws the chart for the theme: a light export of a dark page equals an export of a light page, not the dark one', async () => {
      const make = async (page: string | null, theme?: 'light'): Promise<string> => {
        if (page === null) document.documentElement.removeAttribute('data-folio-theme');
        else document.documentElement.setAttribute('data-folio-theme', page);
        try {
          return chartSvg(await exporter().export(theme === undefined ? source(CHART) : { ...source(CHART), theme }));
        } finally {
          document.documentElement.removeAttribute('data-folio-theme');
        }
      };

      const lightFromDark = await make('dark', 'light');
      const dark = await make('dark');
      const light = await make(null);

      expect(lightFromDark.startsWith('light\n<svg')).toBe(true);
      expect(lightFromDark).toBe(light);
      expect(dark.startsWith('dark\n<svg')).toBe(true);
      expect(dark).not.toBe(lightFromDark);
    });
  });

  it('keeps the rendered content: highlighted code without its toolbar, math, Vega as inline SVG, no page bookkeeping', async () => {
    const result = await exporter().export(source(DOC));
    const content = article(parse(result));

    const code = content.querySelector('.folio-code');
    expect(code).not.toBeNull();
    expect(code?.querySelector('span[style]')).not.toBeNull(); // Shiki's colours, baked into the markup
    expect(content.querySelector('.folio-code-tools')).toBeNull();
    expect(content.querySelector('.katex')).not.toBeNull();

    const chart = content.querySelector('.folio-vega');
    expect(chart?.querySelector(':scope > svg')).not.toBeNull();
    expect(chart?.querySelector('pre.folio-vega-source')).toBeNull(); // the hidden spec is gone once drawn
    expect(chart?.querySelectorAll('rect, path').length).toBeGreaterThan(0);

    for (const el of content.querySelectorAll('*')) {
      for (const name of el.getAttributeNames()) {
        expect(name.startsWith('data-source-') || name === 'data-task-marker' || name.startsWith('on'), `${el.tagName} ${name}`).toBe(false);
      }
    }

    expect(content.querySelector('input[type="checkbox"]')?.hasAttribute('disabled')).toBe(true);
  });

  it('replaces only the images the preview loads with tokens; inline images stay; blocked remote images stay out', async () => {
    const result = await exporter().export(source(DOC));
    const content = article(parse(result));

    expect(result.images).toEqual([{ token: `folio-export-image-${NONCE}-0`, url: `${BASE}images/a.png` }]);
    expect(content.querySelector('img[alt="local"]')?.getAttribute('src')).toBe(`folio-export-image-${NONCE}-0`);
    expect(result.html.split(`src="folio-export-image-${NONCE}-0"`)).toHaveLength(2); // exactly once, as an src attribute
    expect(content.querySelector('img[alt="inline"]')?.getAttribute('src')).toBe('data:image/png;base64,iVBORw0KGgo=');

    const far = content.querySelector('img[alt="far"]');
    expect(far?.hasAttribute('src')).toBe(false);
    expect(far?.classList.contains('folio-blocked-image')).toBe(true);
    expect(far?.getAttribute('title')).toBe('Remote image not loaded: https://images.example.test/r.png');
    expect(far?.hasAttribute('data-folio-remote-src')).toBe(false);
    expect(result.html).not.toMatch(/(?:src|href)="https:\/\/images\.example\.test/); // only in the explaining title
  });

  it('asks the host for allowed remote images too', async () => {
    const result = await exporter().export(source(DOC, REMOTE_OK));
    expect(result.images.map((i) => i.url)).toEqual([`${BASE}images/a.png`, 'https://images.example.test/r.png']);
    expect(result.images.map((i) => i.token)).toEqual([`folio-export-image-${NONCE}-0`, `folio-export-image-${NONCE}-1`]);
  });

  it('points in-document links at the prefixed heading ids and keeps other links', async () => {
    const content = article(parse(await exporter().export(source(DOC))));
    expect(content.querySelector('h2')?.id).toBe('user-content-section-two');
    expect(content.querySelector('a[href="#user-content-section-two"]')?.textContent).toBe('the section');
    expect(content.querySelector('a[href="https://example.com/x"]')?.textContent).toBe('web');
  });

  it('leaves out KaTeX styles, fonts and the font notice when there is no math', async () => {
    const loadFont = vi.fn(() => Promise.resolve(FONT_DATA));
    const result = await exporter({ loadFont }).export(source('# Plain\n\ntext\n'));
    expect(loadFont).not.toHaveBeenCalled();
    expect(result.html).not.toContain('KaTeX_Main');
    expect(result.html).not.toContain(KATEX_FONT_NOTICE);
    expect(result.images).toEqual([]);
  });

  it('keeps the user stylesheet but loads nothing through it', async () => {
    const userCss = '@import url(https://evil.test/a.css);\n.folio-markdown h1 { color: rebeccapurple; background: url(https://evil.test/b.png); }\n/* </style><script>x()</script> */';
    const result = await exporter({ userCss: () => userCss }).export(source('# A\n'));
    const doc = parse(result);
    expect(doc.querySelectorAll('style')).toHaveLength(1);
    expect(doc.querySelector('script')).toBeNull();
    const css = doc.querySelector('style')?.textContent ?? '';
    expect(css).toContain('color: rebeccapurple');
    expect(css).not.toContain('evil.test');
    expect(css).not.toContain('@import');
  });

  it('keeps every sanitizer guarantee for the XSS corpus, end to end through the file', async () => {
    for (const policy of [LOCAL, REMOTE_OK]) {
      for (const c of XSS_CORPUS) {
        const result = await exporter().export(source(c.markdown, policy));
        expect(result.html, c.name).not.toMatch(/<script/i);
        const doc = parse(result);
        const content = article(doc);
        expect(content.querySelector('script, iframe, frame, object, embed, base, meta, link, form, template, style:not(svg style)'), c.name).toBeNull();
        // The tokens stand for the URLs the preview loaded; put them back for the preview's own checks.
        for (const image of result.images) content.querySelector(`img[src="${image.token}"]`)?.setAttribute('src', image.url);
        const copy = content.cloneNode(true) as Element;
        for (const el of copy.querySelectorAll('[data-folio-block-state]')) el.removeAttribute('data-folio-block-state');
        // The title of an error box is app UI the page writes (showBlockError), not document content.
        for (const el of copy.querySelectorAll('.folio-block-error-title')) el.remove();
        expect(violations(fromDom(copy), policy), c.name).toEqual([]);
        expect(doc.head.querySelectorAll('script, base, link')).toHaveLength(0);
      }
    }
  }, 60_000);

  it('cleans what a block renderer put in, as a second wall behind its own sanitizer', async () => {
    const hostile: PageBlockRenderer = {
      kind: 'mermaid',
      mount(el) {
        el.insertAdjacentHTML(
          'beforeend',
          '<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" onload="x()">' +
            '<script>x()</script><style>.n{fill:red}</style><a href="javascript:x()"><text>t</text></a>' +
            '<image href="https://evil.test/i.png"/><image xlink:href="https://evil.test/j.png"/><use href="#n1"/>' +
            '<image href="data:image/png;base64,AA=="/><foreignObject><iframe src="https://evil.test/"></iframe></foreignObject></svg>',
        );
      },
    };
    const result = await exporter({ renderers: [hostile] }).export(source('```mermaid\ngraph TD; A-->B\n```\n'));
    const svg = article(parse(result)).querySelector('.folio-mermaid svg');
    expect(svg).not.toBeNull();
    expect(svg?.hasAttribute('onload')).toBe(false);
    expect(svg?.querySelector('script, iframe')).toBeNull();
    expect(svg?.querySelector('style')?.textContent).toBe('.n{fill:red}'); // SVG styles are the diagram's own
    expect(svg?.querySelector('a')?.hasAttribute('href')).toBe(false);
    const refs = [...(svg?.querySelectorAll('image, use') ?? [])].map((e) => e.getAttribute('href') ?? e.getAttribute('xlink:href'));
    expect(refs).toEqual([null, null, '#n1', 'data:image/png;base64,AA==']);
    expect(result.html).not.toContain('evil.test');
  });

  it('counts blocks that ended as error boxes', async () => {
    const failing: PageBlockRenderer = {
      kind: 'mermaid',
      mount() {
        return Promise.reject(new Error('Parse error on line 1'));
      },
    };
    const result = await exporter({ renderers: [failing] }).export(source('```mermaid\nnot a diagram\n```\n\n$\\frac{$\n'));
    expect(result.blockErrors).toBe(2); // the page's diagram error and the worker's formula error
    expect(article(parse(result)).querySelector('.folio-mermaid.folio-block-error')?.textContent).toContain('Parse error on line 1');
  });

  it('refuses other languages and documents over the preview limit, and reports render failures', async () => {
    await expect(exporter().export(source('a,b\n1,2\n', LOCAL, 'csv'))).rejects.toMatchObject({ code: 'forbidden' });
    await expect(exporter({ thresholdBytes: () => 10 }).export(source('# more than ten bytes\n'))).rejects.toMatchObject({ code: 'forbidden' });
    const broken: RenderBackend = { render: () => Promise.reject(new Error('worker died')), dispose: () => undefined };
    await expect(exporter({ createBackend: () => broken }).export(source('# A\n'))).rejects.toBeInstanceOf(Error);
    const failed: RenderBackend = {
      render: (r) => Promise.resolve({ id: r.id, blocks: [], lineCount: 1, parseMs: 0, hastMs: 0, blocksMs: 0, remoteBlocked: 0, error: 'boom' }),
      dispose: () => undefined,
    };
    const error = await exporter({ createBackend: () => failed }).export(source('# A\n')).catch((e: unknown) => e);
    expect(error).toBeInstanceOf(BridgeRequestError);
    expect((error as BridgeRequestError).code).toBe('internal');
  });

  it('disposes its render backend and removes its stage, also when a step fails', async () => {
    const used: ReturnType<typeof backend>[] = [];
    const tracking = (): RenderBackend => {
      const b = backend();
      used.push(b);
      return b;
    };
    await exporter({ createBackend: tracking }).export(source('# A\n'));
    await expect(exporter({ createBackend: tracking, styles: () => Promise.reject(new Error('chunk failed')) }).export(source('# A\n'))).rejects.toThrow('chunk failed');
    expect(used.map((b) => b.disposed)).toEqual([true, true]);
    expect(document.querySelector('.folio-export-stage')).toBeNull();
  });

  it('runs exports one at a time and a failed one does not block the next', async () => {
    const x = exporter();
    const first = x.export(source('# One\n'));
    const second = x.export(source('# Two\n', LOCAL, 'plaintext'));
    const third = x.export(source('# Three\n'));
    const [a, b, c] = await Promise.allSettled([first, second, third]);
    expect(a.status).toBe('fulfilled');
    expect(b.status).toBe('rejected');
    expect(c.status === 'fulfilled' && c.value.html.includes('Three')).toBe(true);
  });

  it('an export whose render is stopped at its limit is refused with the reason, and the next export runs (ADR 0862)', async () => {
    const dispose = vi.fn();
    const stopped: RenderBackend = { render: () => Promise.reject(new RenderTimeoutError(90_000)), dispose };
    let first = true;
    const e = exporter({
      createBackend: () => {
        if (!first) return backend();
        first = false;
        return stopped;
      },
    });
    await expect(e.export(source('# a\n'))).rejects.toMatchObject({ code: 'internal', message: expect.stringContaining('takes too long') as string });
    expect(dispose).toHaveBeenCalledTimes(1);
    expect(document.querySelector('.folio-export-stage')).toBeNull();
    expect((await e.export(source('# b\n'))).html).toContain('<h1');
  });

  it('a file whose diagrams never get their turn is still finished before the host stops waiting (ADR 0864)', async () => {
    vi.useFakeTimers();
    try {
      const asked = performance.now();
      const slow: RenderBackend = {
        render: async (request) => {
          await new Promise((r) => setTimeout(r, 80_000));
          return renderer.render(request);
        },
        dispose: () => undefined,
      };
      const stuck: PageBlockRenderer = {
        kind: 'mermaid',
        mount: (_el, _signal, clock) => {
          clock.queued();
          return new Promise<void>(() => undefined);
        },
      };
      let took = 0;
      const run = exporter({ createBackend: () => slow, renderers: [stuck] })
        .export(source('```mermaid\nflowchart TD\nA-->B\n```\n'))
        .then((r) => {
          took = performance.now() - asked;
          return r;
        });
      await vi.advanceTimersByTimeAsync(120_000);
      const result = await run;
      expect(result.blockErrors).toBe(1);
      expect(result.html).toContain('the blocks before it took too long');
      expect(took).toBeGreaterThanOrEqual(EXPORT_BLOCKS_BY_MS);
      expect(took).toBeLessThan(110_000);
    } finally {
      vi.useRealTimers();
    }
  });
});
