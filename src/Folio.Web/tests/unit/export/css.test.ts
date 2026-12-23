// The export stylesheet (folio-u6y.2, ADR 0602): which url()s count as loading something, the user stylesheet's
// neutralization, the </style escape, KaTeX font inlining and the "built-in styles load nothing" guard.
import { readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it, vi } from 'vitest';
import { blobToDataUrl, buildStylesheet, escapeStyleText, externalUrls, inlineFonts, neutralizeUserCss } from '../../../src/export/css';
import { buildExportDocument, escapeHtml, pageStyle } from '../../../src/export/document';

const WOFF2 = 'data:font/woff2;base64,d09GMgABAAAAA==';

describe('externalUrls', () => {
  it('finds every non-data url() in all three quoting forms', () => {
    const css = `a{background:url(x.png)} b{background:url( "y.png" )} c{background:URL('z.png')} d{mask:url("data:image/svg+xml,%3Csvg%3E")} e{background:url(data:image/png;base64,AA==)}`;
    expect(externalUrls(css)).toEqual(['x.png', 'y.png', 'z.png']);
  });
});

describe('neutralizeUserCss', () => {
  it('drops @import rules and turns every non-data url() into none', () => {
    const css = `@import url("https://evil.test/a.css");@import 'b.css' screen;\nh1{background:url(https://evil.test/b.png) no-repeat;color:red}\np{background:url("data:image/png;base64,AA==")}\n@font-face{font-family:x;src:url(//evil.test/f.woff2)}`;
    const out = neutralizeUserCss(css);
    expect(out).not.toContain('evil.test');
    expect(out).not.toContain('@import');
    expect(out).toContain('h1{background:none no-repeat;color:red}');
    expect(out).toContain('url("data:image/png;base64,AA==")');
    expect(externalUrls(out)).toEqual([]);
  });
});

describe('escapeStyleText', () => {
  it('makes </style harmless in any case', () => {
    expect(escapeStyleText('a{}</style><script>x()</script></STYLE >')).toBe('a{}<\\/style><script>x()</script><\\/STYLE >');
  });
});

describe('inlineFonts', () => {
  it('loads each distinct font once and puts it in place', async () => {
    const css = '@font-face{src:url(https://app.folio.invalid/assets/A.woff2) format("woff2")}@font-face{src:url("https://app.folio.invalid/assets/A.woff2")}@font-face{src:url(https://app.folio.invalid/assets/B.woff2)}';
    const loadFont = vi.fn((url: string) => Promise.resolve(url.endsWith('A.woff2') ? WOFF2 : 'data:font/woff2;base64,QQ=='));
    const out = await inlineFonts(css, loadFont);
    expect(loadFont).toHaveBeenCalledTimes(2);
    expect(externalUrls(out)).toEqual([]);
    expect(out.split(WOFF2)).toHaveLength(3);
  });

  it('refuses something that is not a woff2 data URL', async () => {
    await expect(inlineFonts('@font-face{src:url(a.woff2)}', () => Promise.resolve('https://evil.test/a.woff2'))).rejects.toThrow('did not load as woff2');
  });
});

describe('buildStylesheet', () => {
  const styles = { base: ['.folio-markdown{color:red}'], katex: '@font-face{font-family:KaTeX_Main;src:url(K.woff2)}' };

  it('includes KaTeX only with math, then the base styles, then the user stylesheet', async () => {
    const loadFont = vi.fn(() => Promise.resolve(WOFF2));
    const without = await buildStylesheet({ styles, userCss: '', includeMath: false, loadFont });
    expect(without).toBe('.folio-markdown{color:red}');
    expect(loadFont).not.toHaveBeenCalled();
    const all = await buildStylesheet({ styles, userCss: 'h1{color:blue}', includeMath: true, loadFont });
    expect(all.indexOf('KaTeX_Main')).toBeLessThan(all.indexOf('.folio-markdown'));
    expect(all.indexOf('.folio-markdown')).toBeLessThan(all.indexOf('h1{color:blue}'));
    expect(externalUrls(all)).toEqual([]);
  });

  it('fails instead of writing a built-in style that would load something', async () => {
    const leaky = { base: ['.x{background:url(assets/bg.png)}'], katex: '' };
    await expect(buildStylesheet({ styles: leaky, userCss: '', includeMath: false, loadFont: () => Promise.resolve(WOFF2) })).rejects.toThrow('assets/bg.png');
  });
});

describe('blobToDataUrl', () => {
  it('reads bytes as a base64 data URL of the blob type', async () => {
    const url = await blobToDataUrl(new Blob([new Uint8Array([0x77, 0x4f, 0x46, 0x32])], { type: 'font/woff2' }));
    expect(url).toBe('data:font/woff2;base64,d09GMg==');
  });
});

describe('buildExportDocument', () => {
  it('escapes the title and writes the theme, CSP and colour scheme', () => {
    const html = buildExportDocument({ title: '<x> & "y"', theme: 'highContrast', css: 'a{}', content: '<article class="folio-markdown"></article>', embedsKatexFonts: false });
    expect(html).toContain('<title>&lt;x&gt; &amp; &quot;y&quot;</title>');
    expect(html).toContain('<html data-folio-theme="highContrast">');
    expect(html).toContain('<meta name="color-scheme" content="dark">');
    expect(html).toContain("default-src 'none'");
    expect(html).not.toContain('<!-- This file embeds the KaTeX fonts');
    expect(escapeHtml('a<b')).toBe('a&lt;b');
  });
});

describe('pageStyle', () => {
  it('paints the printed sheet in a dark theme and leaves the light theme alone (folio-eat, ADR 0811)', () => {
    expect(pageStyle('light')).toBe('');
    expect(pageStyle('dark')).toContain('@page { background: #1e1e1e; }');
    expect(pageStyle('highContrast')).toContain('@page { background: #000000; }');
    expect(pageStyle('highContrastLight')).toBe('');
    const parts = { title: 't', css: 'a{}', content: '', embedsKatexFonts: false };
    expect(buildExportDocument({ ...parts, theme: 'dark' })).toContain('@page { background: #1e1e1e; }');
    expect(buildExportDocument({ ...parts, theme: 'light' })).not.toContain('@page');
    expect(buildExportDocument({ ...parts, theme: 'highContrastLight' })).toContain('<meta name="color-scheme" content="light">');
  });
});

describe('EXPORT_STYLES source list', () => {
  it('inlines every stylesheet the rendered Markdown imports on the page', () => {
    const src = resolve(import.meta.dirname, '../../../src');
    const styles = readFileSync(resolve(src, 'export/styles.ts'), 'utf8');
    const used = new Set<string>(['render/preview.css']); // main.ts imports the preview stylesheet
    for (const name of readdirSync(resolve(src, 'render')).filter((f) => f.endsWith('.ts'))) {
      for (const m of readFileSync(resolve(src, 'render', name), 'utf8').matchAll(/^import '([^']+\.css)';$/gm)) {
        const spec = m[1] ?? '';
        used.add(spec.startsWith('./') ? `render/${spec.slice(2)}` : spec);
      }
    }

    expect(used.size).toBeGreaterThanOrEqual(7);
    for (const sheet of used) {
      const inline = sheet.startsWith('render/') ? `'../${sheet}?inline'` : `'${sheet}?inline'`;
      expect(styles, sheet).toContain(inline);
    }
  });
});
