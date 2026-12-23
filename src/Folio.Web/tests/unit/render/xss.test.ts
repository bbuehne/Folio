// @vitest-environment jsdom
// The page's own barrier (folio-7aq.5, ADR 0230): `buildNode` (inert document, own allowlist, DOMPurify
// in place) must hold even when the worker is bypassed and hands it hostile light trees. jsdom, not
// happy-dom: DOMPurify refuses to sanitize in place under happy-dom 21 (see patch.test.ts).
import { describe, expect, it } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import type { LightNode } from '../../../src/render/blocks';
import { buildNode } from '../../../src/render/patch';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { fromDom, violations } from './xssChecks';
import { XSS_CORPUS } from './xssCorpus';
import { isOwnAttribute, NOTEBOOK_XSS_CORPUS } from './xssCorpusNotebook';

const BASE = 'https://doc-0123456789abcdef.folio.invalid/';
const el = (tag: string, attrs: [string, string][], children: LightNode[] = []): LightNode => ({ t: 'e', tag, attrs, children });

function mount(nodes: readonly LightNode[], policy: ContentPolicy): HTMLElement {
  const root = document.createElement('div');
  for (const n of nodes) root.append(buildNode(document, n, policy));
  return root;
}

describe('page barrier on hostile light trees (worker bypassed)', () => {
  const policy: ContentPolicy = { resourceBase: BASE, remoteAllowed: false };

  it.each([
    ['script', el('script', [], [{ t: 'x', text: 'window.__pwned=1' }])],
    ['iframe srcdoc', el('iframe', [['srcdoc', '<script>x</script>']])],
    ['svg onload', el('svg', [['onload', 'x()']])],
    ['math', el('math', [], [el('mi', [['xlink:href', 'javascript:x']])])],
    ['form', el('form', [['action', 'https://evil.test/']], [el('input', [['name', 'q']])])],
    ['object', el('object', [['data', 'https://evil.test/x']])],
    ['embed', el('embed', [['src', 'https://evil.test/x']])],
    ['base', el('base', [['href', 'https://evil.test/']])],
    ['meta refresh', el('meta', [['http-equiv', 'refresh'], ['content', '0;url=https://evil.test/']])],
    ['link stylesheet', el('link', [['rel', 'stylesheet'], ['href', 'https://evil.test/x.css']])],
    ['style element', el('style', [], [{ t: 'x', text: '*{background:url(https://evil.test/a)}' }])],
    ['template', el('template', [], [el('img', [['src', 'x'], ['onerror', 'x()']])])],
  ])('never builds %s', (_name, node) => {
    const root = mount([el('div', [], [node])], policy);
    expect(root.querySelector('script, iframe, svg, math, form, input[name], object, embed, base, meta, link, style, template')).toBeNull();
    expect(violations(fromDom(root), policy)).toEqual([]);
  });

  it('drops handlers, unsafe URLs, unknown attributes and uppercase attribute names', () => {
    const root = mount([
      el('p', [['onclick', 'x()'], ['ONCLICK', 'x()'], ['formaction', 'javascript:x'], ['srcset', 'x 1x'], ['xmlns', 'x']], [
        el('a', [['href', 'javascript:x'], ['ping', 'https://evil.test/']], [{ t: 'x', text: 'a' }]),
        el('a', [['href', ' jav\tascript:x']], [{ t: 'x', text: 'b' }]),
        el('a', [['href', 'data:text/html,<script>x</script>']], [{ t: 'x', text: 'c' }]),
        el('img', [['src', 'javascript:x']]),
        el('img', [['src', '../secret.png']]),
        el('img', [['src', '..%2fsecret.png']]),
        el('img', [['src', 'file:///C:/Windows/win.ini']]),
        el('span', [['href', 'https://x.test/']]),
        el('a', [['src', 'https://x.test/a.png']]),
      ]),
    ], policy);
    expect(root.querySelectorAll('[href]')).toHaveLength(0);
    expect(root.querySelectorAll('[src]')).toHaveLength(0);
    expect(root.querySelector('p')?.getAttributeNames()).toEqual([]);
    expect(violations(fromDom(root), policy)).toEqual([]);
  });

  it('drops unprefixed ids and names, app classes and non-checkbox inputs', () => {
    const root = mount([
      el('div', [['id', 'folio-preview'], ['class', 'folio-remote-bar markdown-alert']], [
        el('a', [['name', 'app'], ['aria-describedby', 'user-content-x folio-preview']]),
        el('h2', [['id', 'user-content-ok']]),
        el('input', [['type', 'text'], ['value', 'x'], ['name', 'q']]),
      ]),
    ], policy);
    const div = root.querySelector('div');
    expect(div?.id).toBe('');
    expect(div?.className).toBe('markdown-alert');
    expect(root.querySelector('a')?.getAttributeNames()).toEqual([]);
    expect(root.querySelector('h2')?.id).toBe('user-content-ok');
    expect(root.querySelector('input')?.getAttributeNames()).toEqual([]);
  });

  it('refuses dangerous style values even when the worker would have passed them', () => {
    const root = mount([
      el('span', [['style', 'background:url(https://evil.test/a.png)']]),
      el('span', [['style', 'position:fixed;top:0;z-index:9999']]),
      el('span', [['style', 'color:red;background:u\\72l(x)']]),
      el('span', [['style', 'width:expression(alert(1))']]),
      el('span', [['style', 'color: red; position: absolute']]),
    ], policy);
    const styles = [...root.querySelectorAll('span')].map((s) => s.getAttribute('style'));
    expect(styles).toEqual([null, null, null, null, 'color: red']);
  });

  it('loads relative and remote images only when the policy allows them', () => {
    const nodes = [el('img', [['src', `${BASE}images/a.png`]]), el('img', [['src', 'https://example.com/r.png']]), el('img', [['src', 'https://doc-ffffffffffffffff.folio.invalid/x.png']])];
    // Without a resource base the folder host is just another Folio host: refused.
    const untitled = mount(nodes, { remoteAllowed: false });
    expect([...untitled.querySelectorAll('img')].map((i) => i.getAttribute('src'))).toEqual([null, null, null]);
    const blocked = mount(nodes, { resourceBase: BASE, remoteAllowed: false });
    expect([...blocked.querySelectorAll('img')].map((i) => i.getAttribute('src'))).toEqual([`${BASE}images/a.png`, null, null]);
    const allowed = mount(nodes, { resourceBase: BASE, remoteAllowed: true });
    expect([...allowed.querySelectorAll('img')].map((i) => i.getAttribute('src'))).toEqual([`${BASE}images/a.png`, 'https://example.com/r.png', null]);
  });
});

describe('XSS corpus through the whole pipeline (worker + page)', () => {
  for (const policy of [{ remoteAllowed: false }, { resourceBase: BASE, remoteAllowed: true }] satisfies ContentPolicy[]) {
    it(`leaves nothing executable (${policy.remoteAllowed ? 'remote allowed' : 'nothing allowed'})`, async () => {
      const renderer = new MarkdownRenderer();
      for (const c of XSS_CORPUS) {
        // renderAsync: KaTeX and Shiki output (ADR 0260) goes through the page barrier too.
        const r = await renderer.renderAsync({ id: 1, text: c.markdown, baseId: null, policy });
        const root = mount(r.blocks.flatMap((b) => (b.node === undefined ? [] : [b.node])), policy);
        expect(violations(fromDom(root), policy), c.name).toEqual([]);
        expect(root.querySelector('script, iframe, svg, math, form, object, embed, base, meta, link, style'), c.name).toBeNull(); // no corpus formula draws SVG
      }
    });

    it(`leaves nothing executable of a notebook (${policy.remoteAllowed ? 'remote allowed' : 'nothing allowed'})`, async () => {
      const renderer = new MarkdownRenderer();
      for (const c of NOTEBOOK_XSS_CORPUS) {
        const r = await renderer.renderAsync({ id: 1, text: c.notebook, format: 'notebook', baseId: null, policy });
        const root = mount(r.blocks.flatMap((b) => (b.node === undefined ? [] : [b.node])), policy);
        expect(root.childElementCount, c.name).toBeGreaterThan(0);
        for (const e of root.querySelectorAll('*')) for (const n of e.getAttributeNames()) if (isOwnAttribute(n, e.getAttribute(n) ?? '')) e.removeAttribute(n);
        expect(violations(fromDom(root), policy), c.name).toEqual([]);
        expect(root.querySelector('script, iframe, svg, math, form, object, embed, base, meta, link, style'), c.name).toBeNull();
      }
    });
  }
});
