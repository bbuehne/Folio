// @vitest-environment jsdom
// Mermaid's SVG to safe DOM (folio-7aq.7, ADR 0291) on real Mermaid 13.0.0 output recorded in Edge
// (`scripts/record-mermaid.ts`, ids `user-content-mermaid-r1`) and on hostile SVG. jsdom, not happy-dom: DOMPurify
// refuses to sanitize in place under happy-dom.
import { readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { sanitizeMermaidCss } from '../../../src/render/mermaidPolicy';
import { MermaidSvgError, sanitizeMermaidSvg } from '../../../src/render/mermaidSvg';
import { purifyScopeContent } from '../../../src/render/purify';
import { isSafeHref } from '../../../src/render/urlPolicy';
import { fromDom, violations } from './xssChecks';

const D = 'user-content-mermaid-r1';
const DIR = resolve(import.meta.dirname, 'mermaid-recorded');
const RECORDED = readdirSync(DIR)
  .filter((f) => f.endsWith('.svg'))
  .map((f) => [f.replace(/\.svg$/, ''), readFileSync(resolve(DIR, f), 'utf8')] as const);
const POLICY = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };

/** The builder, then the scoped DOMPurify pass, inside a mermaid scope root (as the page mounts it). */
function mount(svg: string, id = D): HTMLElement {
  const diagram = sanitizeMermaidSvg(svg, id, document.implementation.createHTMLDocument(''));
  purifyScopeContent(diagram, 'mermaid');
  const root = document.createElement('div');
  root.className = 'folio-mermaid';
  root.setAttribute('data-folio-block', 'mermaid');
  root.appendChild(document.importNode(diagram, true));
  const host = document.createElement('div');
  host.appendChild(root);
  return host;
}

/** Element counts per tag, leaving out what the scope drops on purpose (foreignObject and its content). */
function tagCounts(root: Element): Map<string, number> {
  const counts = new Map<string, number>();
  for (const el of root.querySelectorAll('*')) {
    if (el.closest('foreignObject') !== null) continue;
    const tag = el.localName.toLowerCase();
    counts.set(tag, (counts.get(tag) ?? 0) + 1);
  }

  return counts;
}

/** Every structural safety property, beyond the shared checks. */
function assertSafe(host: HTMLElement): void {
  expect(violations(fromDom(host), POLICY)).toEqual([]);
  const svg = host.querySelector('svg');
  expect(svg).not.toBeNull();
  const ids = new Set<string>();
  for (const el of host.querySelectorAll('*')) {
    for (const name of el.getAttributeNames()) {
      expect(name.startsWith('on'), `${el.localName} ${name}`).toBe(false);
      expect(name.includes(':'), `${el.localName} ${name}`).toBe(false);
    }

    const id = el.getAttribute('id');
    if (id !== null) {
      expect(id.startsWith('user-content-mermaid-'), id).toBe(true);
      ids.add(id);
    }

    const href = el.getAttribute('href');
    if (href !== null) {
      expect(el.localName).toBe('a');
      expect(isSafeHref(href)).toBe(true);
    }
  }

  // Every url(...) left anywhere is a reference into this same diagram.
  const refs = [...host.innerHTML.matchAll(/url\(([^)]*)\)/g)].map((m) => (m[1] ?? '').replace(/&quot;|["']/g, '').trim());
  for (const ref of refs) expect(ref, ref).toMatch(/^#user-content-mermaid-/);
  expect(host.querySelector('script, foreignObject, foreignobject, image, use, iframe, animate, set, img')).toBeNull();
  for (const style of host.querySelectorAll('style')) {
    const text = style.textContent;
    expect(sanitizeMermaidCss(text, null)).toBe(text); // a fixed point of the CSS filter
    expect(text).not.toMatch(/@|\\|<|position\s*:|z-index/);
  }
}

describe('recorded Mermaid output', () => {
  it('covers the diagram types', () => {
    const names = RECORDED.map(([n]) => n);
    for (const n of ['flowchart', 'sequence', 'class', 'state', 'gantt', 'pie', 'er', 'journey', 'mindmap', 'gitgraph', 'hostileFlowchart', 'hostileSequence']) expect(names).toContain(n);
  });

  it.each(RECORDED)('%s: safe after both layers', (_name, svg) => {
    assertSafe(mount(svg));
  });

  it.each(RECORDED)('%s: keeps every element but foreignObject (the diagram is not gutted)', (_name, svg) => {
    const original = new DOMParser().parseFromString(`<!doctype html><body>${svg}`, 'text/html').body;
    const expected = tagCounts(original);
    expected.delete('foreignobject');
    const actual = tagCounts(mount(svg));
    for (const tag of ['div']) actual.delete(tag);
    expect(Object.fromEntries(actual)).toEqual(Object.fromEntries(expected));
  });

  it.each(RECORDED)('%s: keeps the label text and most of the styling', (_name, svg) => {
    const original = new DOMParser().parseFromString(`<!doctype html><body>${svg}`, 'text/html').body;
    const host = mount(svg);
    const text = (root: Element): string =>
      [...root.querySelectorAll('text, tspan, title, desc')]
        .filter((e) => e.closest('foreignObject') === null)
        .map((e) => e.textContent)
        .join('|');
    expect(text(host)).toBe(text(original));
    // Mermaid 13 writes no <style>: colours, font and line widths are variables on the root, used by the shapes. Every
    // variable it defines must survive with its value, and every reference to one must still be there.
    const variables = (root: Element): string[] =>
      (root.querySelector('svg')?.getAttribute('style') ?? '').split(';').filter((d) => /^\s*--/.test(d)).map((d) => d.replace(/\s+/g, '')).sort();
    expect(variables(original).length).toBeGreaterThanOrEqual(2); // the font and its size, at least
    expect(variables(host)).toEqual(variables(original));
    const references = (root: Element): number => [...root.querySelectorAll('svg, svg *')].reduce((n, e) => n + e.getAttributeNames().filter((a) => (e.getAttribute(a) ?? '').includes('var(--_')).length, 0);
    expect(references(original)).toBeGreaterThan(0);
    expect(references(host)).toBe(references(original));
  });

  it.each(RECORDED)('%s: the DOMPurify pass agrees with the builder (changes nothing)', (_name, svg) => {
    const diagram = sanitizeMermaidSvg(svg, D, document.implementation.createHTMLDocument(''));
    const before = diagram.outerHTML;
    purifyScopeContent(diagram, 'mermaid');
    expect(diagram.outerHTML).toBe(before);
  });

  it('turns ids that are not prefixed into diagram ids and follows the references', () => {
    // Mermaid 13 gives only the root an id, so the recordings no longer show this; a gradient of a later version would.
    const host = mount(`<svg id="${D}" xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="grad"></linearGradient></defs><rect fill="url(#grad)" width="1" height="1"/></svg>`);
    expect(host.querySelector(`[id="${D}--grad"]`)).not.toBeNull();
    expect(host.querySelector('rect')?.getAttribute('fill')).toBe(`url(#${D}--grad)`);
  });

  it('keeps a safe link of a flowchart node as href and never a javascript: one', () => {
    const host = mount(RECORDED.find(([n]) => n === 'hostileFlowchart')?.[1] ?? '');
    const links = [...host.querySelectorAll('a')].map((a) => a.getAttribute('href'));
    expect(links).toContain('https://example.com/');
    expect(links.join(' ')).not.toMatch(/javascript/i);
  });

  it('keeps markup in a label as text, never as an element', () => {
    const host = mount(RECORDED.find(([n]) => n === 'hostileSequence')?.[1] ?? '');
    expect(host.querySelector('img, [onerror]')).toBeNull();
    expect(host.textContent).toContain('<img src=x onerror=alert(1)>');
  });
});

describe('hostile SVG (Mermaid bypassed)', () => {
  const svg = (inner: string, attrs = ''): string => `<svg id="${D}" xmlns="http://www.w3.org/2000/svg" ${attrs}>${inner}</svg>`;

  it.each([
    ['script', svg('<script>window.__pwned=1</script><g><text>ok</text></g>')],
    ['onload', svg('<g><text>ok</text></g>', 'onload="window.__pwned=1"')],
    ['handler on a child', svg('<rect onclick="window.__pwned=1" onmouseover="x()" width="1" height="1"/><text>ok</text>')],
    ['foreignObject with html', svg('<foreignObject width="10" height="10"><div xmlns="http://www.w3.org/1999/xhtml"><img src=x onerror="window.__pwned=1"></div></foreignObject><text>ok</text>')],
    ['javascript link', svg('<a href="javascript:window.__pwned=1"><text>ok</text></a><a xlink:href="javascript:alert(1)"><text>x</text></a>')],
    ['use of remote content', svg('<use href="https://evil.test/x.svg#a"/><use xlink:href="#x"/><text>ok</text>')],
    ['image', svg('<image href="https://evil.test/x.png" width="10" height="10"/><text>ok</text>')],
    ['animate to javascript', svg('<a><animate attributeName="href" to="javascript:alert(1)"/><set attributeName="href" to="javascript:alert(1)"/><text>ok</text></a>')],
    ['feImage', svg('<filter id="f"><feImage href="https://evil.test/x.png"/></filter><text>ok</text>')],
    ['style element with remote and escapes', svg(`<style>@import url(https://evil.test/x.css); #${D} .a{background:url(https://evil.test/y.png)} #${D} .b{fill:\\75rl(x)} body{display:none}</style><text>ok</text>`)],
    ['style breakout', svg(`<style>#${D} .a{fill:red}</style><style>&lt;/style&gt;&lt;script&gt;window.__pwned=1&lt;/script&gt;</style><text>ok</text>`)],
    ['clobbering ids', svg('<g id="app"><text id="folio-preview">ok</text></g><g id="getElementById"/><g id="__proto__"/>')],
    ['remote reference in attributes', svg('<rect fill="url(https://evil.test/p.svg#x)" filter="url(https://evil.test/f.svg#f)" clip-path="url(https://evil.test/c.svg#c)" width="1" height="1"/><text>ok</text>')],
    ['remote reference in style', svg('<rect style="fill:url(https://evil.test/x);position:fixed;z-index:9;background-image:url(x)" width="1" height="1"/><text>ok</text>')],
    ['namespaced attributes', svg('<g xml:base="https://evil.test/" xlink:title="x"><text>ok</text></g>')],
    ['app classes', svg('<g class="folio-remote-bar folio-markdown node"><text>ok</text></g>')],
    ['html integration points', svg('<g><title><iframe srcdoc="x"></iframe></title><desc><img src=x onerror="window.__pwned=1"></desc><text>ok</text></g>')],
    ['math in svg', svg('<math><mi xlink:href="javascript:alert(1)">x</mi></math><text>ok</text>')],
    ['data and xlink on a', svg('<a href="data:text/html,x" data-x="1"><text>ok</text></a>')],
  ])('%s', (_name, input) => {
    const host = mount(input);
    assertSafe(host);
    expect(host.textContent).toContain('ok');
    expect(host.querySelector('[id="app"], [id="folio-preview"], [id="getElementById"], [id="__proto__"]')).toBeNull();
    expect(host.querySelector('.folio-remote-bar, .folio-markdown')).toBeNull();
  });

  it.each([
    ['a remote reference', '--_l: url(https://evil.test/x)'],
    ['a function that is not known', '--_l: image-set("https://evil.test/x" 1x)'],
    ['a fallback with a remote reference', '--_l: var(--mermaid-lineColor, url(https://evil.test/x))'],
    ["the page's own variable", '--_l: var(--folio-md-bg)'],
    ["setting the page's own variable", '--folio-md-bg: red'],
    ['setting a Mermaid page variable', '--mermaid-lineColor: red'],
    ['an escape', '--_l: \\75rl(x)'],
    ['a comment', '--_l: red/**/'],
    ['brackets that do not match', '--_l: calc(1px'],
    ['a quote that does not close', "--_l: 'a"],
  ])('drops a variable on the root with %s', (_name, declaration) => {
    const host = mount(svg('<text>ok</text>', `style='${declaration.replaceAll("'", '&#39;')};--_ok: #123456'`));
    assertSafe(host);
    expect(host.querySelector('svg')?.getAttribute('style')).toBe('--_ok: #123456');
  });

  it('keeps variables only on the root, and references only to the diagram own variables', () => {
    const host = mount(svg('<g style="--_l: red;fill: #fff"><rect fill="var(--_l)" stroke="var(--folio-md-bg)" width="var(--_l)"/><text fill="var(--_l, url(https://evil.test/x))">ok</text></g>'));
    assertSafe(host);
    expect(host.querySelector('g')?.getAttribute('style')).toBe('fill: #fff');
    expect(host.querySelector('rect')?.getAttribute('fill')).toBe('var(--_l)');
    for (const name of ['stroke', 'width']) expect(host.querySelector('rect')?.hasAttribute(name)).toBe(false);
    expect(host.querySelector('text')?.hasAttribute('fill')).toBe(false);
  });

  it('prefixes clobbering ids instead of keeping them', () => {
    const host = mount(svg('<g id="app"><text>ok</text></g>'));
    expect(host.querySelector(`[id="${D}--app"]`)).not.toBeNull();
  });

  it.each([
    ['not svg', `<div id="${D}">x</div>`],
    ['another id', svg('').replace(D, 'user-content-mermaid-r2')],
    ['two roots', `${svg('')}${svg('')}`],
    ['text around', `x${svg('')}`],
    // The HTML parser ends foreign content at <div>: the "diagram" falls apart into several nodes.
    ['html breaking out of svg', svg('<g><div>html</div><text>ok</text></g>')],
    ['empty', ''],
  ])('refuses %s', (_name, input) => {
    expect(() => sanitizeMermaidSvg(input, D, document.implementation.createHTMLDocument(''))).toThrow(MermaidSvgError);
  });

  it('refuses a diagram id that is not Folio s', () => {
    expect(() => sanitizeMermaidSvg(svg(''), 'app', document)).toThrow(MermaidSvgError);
  });

  it('refuses a pathological diagram', () => {
    const deep = `${'<g>'.repeat(400)}${'</g>'.repeat(400)}`;
    expect(() => sanitizeMermaidSvg(svg(deep), D, document.implementation.createHTMLDocument(''))).toThrow(MermaidSvgError);
  });
});

describe('the DOMPurify pass alone', () => {
  it('removes what the builder would have removed, if the builder were bypassed', () => {
    const doc = document.implementation.createHTMLDocument('');
    const wrapper = doc.createElement('div');
    wrapper.className = 'folio-mermaid-diagram';
    wrapper.innerHTML = `<svg id="${D}" onload="x()"><script>x()</script><foreignObject><img src=x onerror=x()></foreignObject><a href="javascript:x()"><text id="app">t</text></a><style>#${D} .a{fill:red} @import url(https://evil.test/); body{x:y} @font-face{src:url(https://evil.test/f)}</style><image href="https://evil.test/x.png"/></svg>`;
    purifyScopeContent(wrapper, 'mermaid');
    const html = wrapper.innerHTML;
    expect(html).not.toMatch(/onload|<script|foreignObject|<img|javascript:|id="app"|@import|evil\.test|body/i);
    expect(wrapper.querySelector('style')?.textContent).toBe(`#${D} .a{fill: red}`);
    expect(wrapper.textContent).toContain('t');
  });
});
