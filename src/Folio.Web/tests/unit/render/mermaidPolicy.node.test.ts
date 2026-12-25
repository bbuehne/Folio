/**
 * The mermaid scope's allowlist (folio-7aq.7, ADR 0291): ids, attribute grammars, the `<style>` rebuild and the
 * worker's placeholder. DOM-free (node environment).
 */
import { describe, expect, it } from 'vitest';
import { blockKindOf, isScopedTag, sanitizeScopedTree, scopedAttributeValue, scopedStyleText, scopeTagNames } from '../../../src/render/blockPolicy';
import {
  isScopedSelector,
  mermaidAttributeValue,
  mermaidPlaceholder,
  sanitizeMermaidCss,
  sanitizeMermaidDeclarations,
  scopedId,
} from '../../../src/render/mermaidPolicy';

const D = 'user-content-mermaid-7';

describe('ids', () => {
  it('prefixes raw ids into the diagram and keeps the diagram own ids', () => {
    expect(scopedId('actor3', D)).toBe(`${D}--actor3`);
    expect(scopedId(`${D}-flowchart-A-0`, D)).toBe(`${D}-flowchart-A-0`);
    expect(scopedId(D, D)).toBe(D);
  });

  it('refuses ids that could clobber or break out', () => {
    expect(scopedId('a b', D)).toBeNull();
    expect(scopedId('x"y', D)).toBeNull();
    expect(scopedId('', D)).toBeNull();
    // Another diagram's prefix is just a raw id here: it is prefixed again, never kept as is.
    expect(scopedId('user-content-mermaid-8-x', D)).toBe(`${D}--user-content-mermaid-8-x`);
  });

  it('accepts only diagram ids on SVG elements', () => {
    expect(mermaidAttributeValue('g', 'id', `${D}-x`, false, D)).toBe(`${D}-x`);
    expect(mermaidAttributeValue('g', 'id', 'user-content-mermaid-8-x', false, D)).toBeNull();
    expect(mermaidAttributeValue('g', 'id', 'app', false, null)).toBeNull();
    expect(mermaidAttributeValue('g', 'id', 'folio-preview', false, null)).toBeNull();
    expect(mermaidAttributeValue('g', 'id', `${D}-x`, false, null)).toBe(`${D}-x`);
  });
});

describe('attributes', () => {
  it.each([
    ['g', 'onclick', 'alert(1)'],
    ['a', 'href', 'javascript:alert(1)'],
    ['a', 'href', ' JaVaScRiPt:alert(1)'],
    ['a', 'href', 'data:text/html,<script>alert(1)</script>'],
    ['g', 'href', 'https://example.com/'],
    ['rect', 'fill', 'url(https://evil.test/x)'],
    ['rect', 'fill', `url(#app)`],
    ['rect', 'style', 'fill: url(https://evil.test/x)'],
    ['rect', 'style', 'background-image: url(x)'],
    ['rect', 'style', 'position: fixed'],
    ['rect', 'filter', 'url(https://evil.test/f.svg#x)'],
    ['path', 'd', 'M0 0 L javascript'],
    ['g', 'transform', 'translate(1,2); x'],
    ['svg', 'xmlns:xlink', 'http://www.w3.org/1999/xlink'],
    ['image', 'href', 'https://evil.test/x.png'],
    ['foreignobject', 'width', '10'],
    ['g', 'class', 'folio-remote-bar'],
    ['g', 'tabindex', '0'],
    ['div', 'data-folio-block', 'mermaid'],
    ['div', 'data-source-start', '1'],
    ['div', 'class', 'folio-remote-bar'],
  ])('drops <%s %s="%s">', (tag, name, value) => {
    expect(mermaidAttributeValue(tag, name, value, false, D)).toBeNull();
  });

  it('keeps what Mermaid writes', () => {
    expect(mermaidAttributeValue('a', 'href', 'https://example.com/', false, D)).toBe('https://example.com/');
    expect(mermaidAttributeValue('rect', 'fill', `url(#${D}-gradient)`, false, D)).toBe(`url(#${D}-gradient)`);
    expect(mermaidAttributeValue('path', 'marker-end', `url(#${D}_flowchart-v2-pointEnd)`, false, D)).toBe(`url(#${D}_flowchart-v2-pointEnd)`);
    expect(mermaidAttributeValue('svg', 'viewBox', '-8 -8 200.5 100', false, D)).toBe('-8 -8 200.5 100');
    expect(mermaidAttributeValue('g', 'transform', 'translate(10, 20) rotate(-45)', false, D)).toBe('translate(10, 20) rotate(-45)');
    expect(mermaidAttributeValue('g', 'class', 'node default evil', false, D)).toBe('node default evil');
    expect(mermaidAttributeValue('svg', 'role', 'graphics-document document', false, D)).toBe('graphics-document document');
    expect(mermaidAttributeValue('div', 'data-folio-block', 'mermaid', true, null)).toBe('mermaid');
    expect(mermaidAttributeValue('div', 'data-source-start', '12', true, null)).toBe('12');
  });

  it('makes a diagram a document a screen reader can read into, not one image', () => {
    expect(mermaidAttributeValue('svg', 'role', 'img', false, D)).toBe('graphics-document document');
  });

  it('keeps passing declarations one by one', () => {
    expect(sanitizeMermaidDeclarations('fill:#f00;undefined;stroke:url(https://x);stroke-width:4px;position:fixed', D)).toBe('fill: #f00; stroke-width: 4px');
    expect(sanitizeMermaidDeclarations('font-family: x;background:url(y)', D)).toBe('font-family: x');
    expect(sanitizeMermaidDeclarations('background:url(y);undefined', D)).toBeNull();
    expect(sanitizeMermaidDeclarations('color: red !important', D)).toBe('color: red !important');
    expect(sanitizeMermaidDeclarations('filter: drop-shadow(1px 2px 3px rgba(0,0,0,0.3))', D)).toBe('filter: drop-shadow(1px 2px 3px rgba(0,0,0,0.3))');
    expect(sanitizeMermaidDeclarations('filter: drop-shadow(1px 2px url(x))', D)).toBeNull();
  });
});

describe('<style>', () => {
  it('keeps rules scoped to the diagram and rebuilds them', () => {
    const css = `#${D}{font-family:"trebuchet ms",verdana,arial,sans-serif;font-size:16px;fill:#333;}#${D} .node rect{fill:#ECECFF;stroke:#9370DB;stroke-width:1px;}#${D} [data-look="neo"].node rect, #${D} .cluster rect{stroke:#000}`;
    expect(sanitizeMermaidCss(css, D)).toBe(
      `#${D}{font-family: "trebuchet ms",verdana,arial,sans-serif; font-size: 16px; fill: #333}\n#${D} .node rect{fill: #ECECFF; stroke: #9370DB; stroke-width: 1px}\n#${D} [data-look="neo"].node rect,#${D} .cluster rect{stroke: #000}`,
    );
  });

  it.each([
    ['unscoped rule', `body{background:red}`],
    ['another diagram', `#user-content-mermaid-8 .node{fill:red}`],
    ['id that only starts like the diagram', `#${D}0 .node{fill:red}`],
    ['sibling combinator escaping', `#${D} ~ div{display:none}`],
    ['adjacent combinator', `#${D} + *{display:none}`],
    ['import', `@import url(https://evil.test/x.css);`],
    ['font-face', `@font-face{font-family:x;src:url(https://evil.test/f.woff)}`],
    ['keyframes', `@keyframes dash{to{stroke-dashoffset:0}}`],
    ['remote background', `#${D} .node{background:url(https://evil.test/x.png)}`],
    ['escape', `#${D} .node{fill:\\75 rl(x)}`],
    ['comment', `#${D} .node{fill:red/**/}`],
    ['style breakout', `#${D} .node{fill:red}</style><script>alert(1)</script>`],
    ['has() selector', `#${D}:has(.x){fill:red}`],
    ['position fixed overlay', `#${D} .node{position:fixed;top:0;left:0;z-index:9999}`],
    ['attribute selector exfiltration', `#${D} [href^="a"]{fill:red}`],
  ])('drops %s', (_name, css) => {
    const out = sanitizeMermaidCss(css, D);
    expect(out).not.toMatch(/url\(\s*['"]?[^#'"]|@|\\|<|position|z-index|body|~|\+|has\(|href/);
    expect(out).toBe('');
  });

  it('without a diagram id (the DOMPurify pass) accepts any diagram prefix but nothing else', () => {
    expect(sanitizeMermaidCss(`#${D} .a{fill:red}`, null)).toBe(`#${D} .a{fill: red}`);
    expect(sanitizeMermaidCss(`#app .a{fill:red}`, null)).toBe('');
    expect(isScopedSelector(`#${D}`, null)).toBe(true);
    expect(isScopedSelector(`#${D}-x .a`, null)).toBe(false);
  });

  it('is reachable through the scope (only for mermaid)', () => {
    expect(scopedStyleText('mermaid', `#${D}{fill:red}`)).toBe(`#${D}{fill: red}`);
    expect(scopedStyleText('math', `#${D}{fill:red}`)).toBeNull();
    expect(scopedStyleText('code', 'x{}')).toBeNull();
  });
});

describe('the scope', () => {
  it('is a block kind with SVG tags, never script-capable ones', () => {
    expect(blockKindOf('mermaid')).toBe('mermaid');
    const tags = scopeTagNames('mermaid');
    for (const t of ['svg', 'g', 'path', 'text', 'tspan', 'style', 'a', 'lineargradient', 'marker', 'div', 'pre', 'code']) expect(tags).toContain(t);
    for (const t of ['script', 'foreignobject', 'image', 'use', 'iframe', 'animate', 'set', 'animatetransform', 'feimage', 'img', 'object', 'embed', 'form', 'input', 'html', 'body', 'meta', 'link', 'base']) {
      expect(isScopedTag('mermaid', t)).toBe(false);
    }
    expect(isScopedTag('math', 'style')).toBe(false);
    expect(isScopedTag('code', 'svg')).toBe(false);
    expect(scopedAttributeValue('mermaid', 'a', 'href', 'javascript:alert(1)', false)).toBeNull();
  });

  it('the worker placeholder passes the scope unchanged', () => {
    const placeholder = mermaidPlaceholder('flowchart TD\n  A["<img src=x onerror=alert(1)>"] --> B', { dataSourceStart: '3', dataSourceEnd: '6' });
    const checked = sanitizeScopedTree('mermaid', placeholder);
    expect(checked).toEqual(placeholder);
    expect(checked.properties).toMatchObject({ dataFolioBlock: 'mermaid', className: ['folio-mermaid'] });
  });
});
