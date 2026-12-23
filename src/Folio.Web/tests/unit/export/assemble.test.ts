// @vitest-environment jsdom
// The content half of the export (folio-u6y.2, ADR 0600, 0601) on hand-built DOM: tokens, what is removed and kept.
import { describe, expect, it } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { IMAGE_TOKEN, newNonce, prepareContent } from '../../../src/export/assemble';

const BASE = 'https://doc-0123456789abcdef.folio.invalid/';
const POLICY: ContentPolicy = { resourceBase: BASE, remoteAllowed: false };
const NONCE = 'ffeeddccbbaa99887766554433221100';

function content(html: string): Element {
  const article = document.createElement('article');
  article.className = 'folio-markdown';
  article.innerHTML = html;
  return article;
}

describe('newNonce', () => {
  it('is 32 lowercase hex digits from the random source', () => {
    expect(newNonce()).toMatch(/^[0-9a-f]{32}$/);
    expect(newNonce((b) => b.fill(0xab))).toBe('ab'.repeat(16));
    expect(newNonce()).not.toBe(newNonce());
  });

  it('makes tokens of the shape the host accepts', () => {
    const root = content(`<p><img src="${BASE}a.png" alt="a"></p>`);
    const { images } = prepareContent(root, POLICY, newNonce());
    expect(images[0]?.token).toMatch(IMAGE_TOKEN);
  });
});

describe('prepareContent', () => {
  it('refuses a nonce of the wrong shape', () => {
    expect(() => prepareContent(content(''), POLICY, 'NOT-HEX')).toThrow('32 lowercase hex');
  });

  it('numbers images in document order and keeps duplicates as separate tokens', () => {
    const root = content(`<img src="${BASE}a.png"><img src="${BASE}b%20c.png"><img src="${BASE}a.png">`);
    const { images, blockedImages } = prepareContent(root, POLICY, NONCE);
    expect(images.map((i) => i.url)).toEqual([`${BASE}a.png`, `${BASE}b%20c.png`, `${BASE}a.png`]);
    expect([...root.querySelectorAll('img')].map((i) => i.getAttribute('src'))).toEqual([0, 1, 2].map((n) => `folio-export-image-${NONCE}-${String(n)}`));
    expect(blockedImages).toBe(0);
  });

  it('takes an image the policy would not load out of the file instead of tokenizing it', () => {
    const root = content('<img src="https://elsewhere.test/x.png" alt="x"><img src="https://doc-ffffffffffffffff.folio.invalid/y.png" alt="y"><img alt="z" class="folio-blocked-image" title="Remote image not loaded: q">');
    const { images, blockedImages } = prepareContent(root, POLICY, NONCE);
    expect(images).toEqual([]);
    expect(blockedImages).toBe(3);
    expect(root.querySelectorAll('img[src]')).toHaveLength(0);
    expect(root.querySelector('img[alt="z"]')?.getAttribute('title')).toBe('Remote image not loaded: q');
  });

  it('removes app UI, finished block sources and page attributes but keeps unfinished sources and block state', () => {
    const root = content(
      '<div class="folio-code" data-folio-block="code" data-folio-block-state="done" data-source-start="3"><div class="folio-code-tools"><button data-folio-code-action="copy"></button></div><code>x</code></div>' +
        '<div class="folio-vega" data-folio-block="vega" data-folio-block-state="done"><pre class="folio-vega-source">{}</pre><svg></svg></div>' +
        '<div class="folio-mermaid folio-block-error" data-folio-block="mermaid" data-folio-block-state="error" data-folio-page-error="true" data-folio-vega-spec="{}"><span class="folio-block-error-title">Mermaid error</span> bad</div>' +
        '<ul><li class="task-list-item"><input type="checkbox" data-task-marker="12" checked> t</li></ul>',
    );
    prepareContent(root, POLICY, NONCE);
    expect(root.querySelector('.folio-code-tools, pre.folio-vega-source')).toBeNull();
    expect(root.querySelector('[data-source-start], [data-task-marker], [data-folio-page-error], [data-folio-vega-spec], [data-folio-code-action]')).toBeNull();
    expect(root.querySelector('.folio-vega')?.getAttribute('data-folio-block-state')).toBe('done');
    expect(root.querySelector('.folio-mermaid')?.textContent).toBe('Mermaid error bad');
    const box = root.querySelector('input');
    expect(box?.hasAttribute('disabled')).toBe(true);
    expect(box?.hasAttribute('checked')).toBe(true);
  });

  it('removes anything that could run or fetch even if it got this far', () => {
    const root = content(
      '<p onclick="x()">a <script>x()</script><iframe src="https://evil.test"></iframe><object data="x"></object><embed src="x"><link rel="stylesheet" href="x"><meta http-equiv="refresh" content="0"><base href="https://evil.test/"><form action="x"><button formaction="y">b</button></form><style>*{}</style><noscript>n</noscript></p>' +
        '<a href="https://example.com/" target="_blank" ping="https://evil.test/">l</a><img src="data:image/png;base64,AA==" srcset="https://evil.test/a.png 2x" onerror="x()">',
    );
    prepareContent(root, POLICY, NONCE);
    expect(root.querySelector('script, iframe, object, embed, link, meta, base, form, style, noscript')).toBeNull();
    expect(root.querySelector('[onclick], [onerror], [srcset], [ping], [target]')).toBeNull();
    expect(root.querySelector('a')?.getAttribute('href')).toBe('https://example.com/');
    expect(root.querySelector('img')?.getAttribute('src')).toBe('data:image/png;base64,AA==');
  });

  it('rewrites a fragment link only when the prefixed id exists and the bare one does not', () => {
    const root = content('<h2 id="user-content-intro">I</h2><h2 id="plain">P</h2><a href="#intro">1</a><a href="#plain">2</a><a href="#missing">3</a><a href="#">4</a>');
    prepareContent(root, POLICY, NONCE);
    expect([...root.querySelectorAll('a')].map((a) => a.getAttribute('href'))).toEqual(['#user-content-intro', '#plain', '#missing', '#']);
  });

  it('reports whether KaTeX output is present', () => {
    expect(prepareContent(content('<span class="katex">x</span>'), POLICY, NONCE).hasMath).toBe(true);
    expect(prepareContent(content('<p>x</p>'), POLICY, NONCE).hasMath).toBe(false);
  });
});
