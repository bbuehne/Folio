// The worker's sanitizer stage against the XSS corpus (folio-7aq.5, ADR 0230). Runs in node: the
// first line of defence needs no DOM. The page's own checks are tested in xss.test.ts (jsdom) and in
// Edge (tests/e2e/sanitize.spec.ts).
import { describe, expect, it } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import type { LightNode } from '../../../src/render/blocks';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { readFixture } from '../markdown/helpers';
import { XSS_CORPUS } from './xssCorpus';
import { type CheckedElement, violations } from './xssChecks';

const BASE = 'https://doc-0123456789abcdef.folio.invalid/';

// One renderer with KaTeX and the grammars loaded on first use (renderAsync), as in the worker.
const shared = new MarkdownRenderer();

async function renderAll(markdown: string, policy: ContentPolicy): Promise<CheckedElement[]> {
  const r = await shared.renderAsync({ id: 1, text: markdown, baseId: null, policy });
  expect(r.error).toBeUndefined();
  const convert = (n: LightNode): CheckedElement[] => (n.t === 'e' ? [{ tag: n.tag, attrs: n.attrs, children: n.children.flatMap(convert) }] : []);
  return r.blocks.flatMap((b) => (b.node === undefined ? [] : convert(b.node)));
}

function render(markdown: string, policy?: ContentPolicy): { elements: CheckedElement[]; text: string; remoteBlocked: number } {
  const r = new MarkdownRenderer().render(policy === undefined ? { id: 1, text: markdown, baseId: null } : { id: 1, text: markdown, baseId: null, policy });
  expect(r.error).toBeUndefined();
  const convert = (n: LightNode): CheckedElement[] => (n.t === 'e' ? [{ tag: n.tag, attrs: n.attrs, children: n.children.flatMap(convert) }] : []);
  const textOf = (n: LightNode): string => (n.t === 'x' ? n.text : n.children.map(textOf).join(''));
  const nodes = r.blocks.flatMap((b) => (b.node === undefined ? [] : [b.node]));
  return { elements: nodes.flatMap(convert), text: nodes.map(textOf).join(''), remoteBlocked: r.remoteBlocked };
}

function find(elements: readonly CheckedElement[], tag: string): CheckedElement[] {
  return elements.flatMap((e) => [...(e.tag === tag ? [e] : []), ...find(e.children, tag)]);
}

const attr = (el: CheckedElement | undefined, name: string): string | undefined => el?.attrs.find(([n]) => n === name)?.[1];

describe('XSS corpus in the render worker', () => {
  for (const policy of [{ remoteAllowed: false }, { resourceBase: BASE, remoteAllowed: true }] satisfies ContentPolicy[]) {
    describe(policy.remoteAllowed ? 'with a folder and remote content allowed' : 'with nothing allowed', () => {
      for (const c of XSS_CORPUS) {
        it(c.name, async () => {
          expect(violations(render(c.markdown, policy).elements, policy)).toEqual([]);
          expect(violations(await renderAll(c.markdown, policy), policy)).toEqual([]);
        });
      }
    });
  }

  it('drops the content of script, style and other raw-text elements instead of showing it', () => {
    const { text } = render('a <script>window.__pwned=1</script> b\n\n<style>body{color:red}</style>\n\n<template>t</template>');
    expect(text).not.toContain('__pwned');
    expect(text).not.toContain('color:red');
  });

  it('never keeps a spoofed source position or Folio data attribute', () => {
    const { elements } = render('<p data-source-start="999" data-source-offset-start="999" data-folio-remote-src="https://evil.test/x.png">x</p>');
    const p = find(elements, 'p')[0];
    expect(attr(p, 'data-source-start')).toBe('1');
    expect(attr(p, 'data-source-offset-start')).toBe('0');
    expect(attr(p, 'data-folio-remote-src')).toBeUndefined();
  });
});

describe('allowed content survives', () => {
  it('keeps colored spans, styled divs, details, kbd, sub and sup (fixtures/markdown/raw-html.md)', () => {
    const { elements, text } = render(readFixture('raw-html.md'));
    const styles = find(elements, 'span').map((s) => attr(s, 'style'));
    expect(styles).toContain('color: red');
    expect(styles).toContain('color: #0a7d2c; font-weight: bold');
    const div = find(elements, 'div').find((d) => attr(d, 'align') === 'center');
    expect(attr(div, 'style')).toBe('background: #eef; padding: 8px; color: #1f2328');
    expect(find(elements, 'details')).toHaveLength(1);
    expect(find(elements, 'summary')).toHaveLength(1);
    expect(find(elements, 'kbd')).toHaveLength(2);
    expect(find(elements, 'mark')).toHaveLength(1);
    expect(find(elements, 'sub')).toHaveLength(1);
    expect(find(elements, 'sup')).toHaveLength(1);
    expect(find(elements, 'script')).toHaveLength(0);
    expect(find(elements, 'iframe')).toHaveLength(0);
    expect(find(elements, 'button')).toHaveLength(0);
    expect(text).toContain('Text after all the hostile elements');
    expect(violations(elements, { remoteAllowed: false })).toEqual([]);
  });

  it('nests Markdown inside a raw HTML block the way a browser does', () => {
    const { elements } = render('<div style="color:blue">\n\n**inner**\n\n</div>\n');
    const div = find(elements, 'div')[0];
    expect(attr(div, 'style')).toBe('color: blue');
    expect(find(div?.children ?? [], 'strong')).toHaveLength(1);
    expect(attr(find(div?.children ?? [], 'p')[0], 'data-source-start')).toBe('3');
  });

  it('keeps GFM tables, task lists, footnotes and alerts with their classes and single-prefixed ids', () => {
    const md = '# Title\n\n| a | b |\n|---|:-:|\n| 1 | 2 |\n\n- [x] done\n- [ ] todo\n\nNote[^1].\n\n[^1]: The note.\n\n> [!NOTE]\n> Hi\n';
    const { elements } = render(md);
    expect(attr(find(elements, 'h1')[0], 'id')).toBe('user-content-title');
    expect(find(elements, 'table')).toHaveLength(1);
    expect(find(elements, 'td').map((td) => attr(td, 'align'))).toEqual([undefined, 'center']);
    const items = find(elements, 'li').filter((li) => attr(li, 'class') === 'task-list-item');
    expect(items).toHaveLength(2);
    expect(find(elements, 'input').map((i) => [attr(i, 'type'), attr(i, 'disabled'), attr(i, 'checked')])).toEqual([
      ['checkbox', '', ''],
      ['checkbox', '', undefined],
    ]);
    const ref = find(elements, 'a').find((a) => attr(a, 'data-footnote-ref') !== undefined);
    const target = attr(ref, 'href')?.slice(1);
    expect(target?.startsWith('user-content-')).toBe(true);
    expect(find(elements, 'li').some((li) => attr(li, 'id') === target)).toBe(true);
    expect(find(elements, 'div').some((d) => attr(d, 'class') === 'markdown-alert markdown-alert-note')).toBe(true);
    expect(violations(elements, { remoteAllowed: false })).toEqual([]);
  });

  it('keeps inline data images', () => {
    const { elements } = render('![a](data:image/png;base64,AAAA) <img src="data:image/gif;base64,R0lGOD">');
    expect(find(elements, 'img').map((i) => attr(i, 'src'))).toEqual(['data:image/png;base64,AAAA', 'data:image/gif;base64,R0lGOD']);
  });
});

describe('images and the content policy', () => {
  const imgs = (markdown: string, policy: ContentPolicy): CheckedElement[] => find(render(markdown, policy).elements, 'img');

  it('resolves relative images against the document folder host', () => {
    const [a, b, c] = imgs('![a](images/sample.png) ![b](./images/sample.png) ![c](images/does%20not%20exist.png)', { resourceBase: BASE, remoteAllowed: false });
    expect(attr(a, 'src')).toBe(`${BASE}images/sample.png`);
    expect(attr(b, 'src')).toBe(`${BASE}images/sample.png`);
    expect(attr(c, 'src')).toBe(`${BASE}images/does%20not%20exist.png`);
  });

  it('refuses images outside the document folder, encoded or not, and root-absolute paths', () => {
    const md = '![a](../secret.png) <img src="..%2fsecret.png"> <img src="%2e%2e/x.png"> <img src="..\\x.png"> <img src="sub/../../x.png"> <img src="/x.png"> <img src="/C:/Windows/win.ini">';
    for (const img of imgs(md, { resourceBase: BASE, remoteAllowed: true })) {
      expect(attr(img, 'src')).toBeUndefined();
      expect(attr(img, 'data-folio-blocked-src')).toBeDefined();
      expect(attr(img, 'title')).toMatch(/^Image outside the document folder/);
    }
  });

  it('stays inside the folder for `..` that does not climb out', () => {
    expect(attr(imgs('![a](sub/../images/a.png)', { resourceBase: BASE, remoteAllowed: false })[0], 'src')).toBe(`${BASE}images/a.png`);
  });

  it('refuses file:, UNC and other schemes in any policy', () => {
    const md = '<img src="file:///C:/Windows/win.ini"> <img src="\\\\server\\share\\x.png"> <img src="ftp://x.test/a.png"> <img src="blob:https://x/1">';
    const [file, unc, ftp, blob] = imgs(md, { resourceBase: BASE, remoteAllowed: true });
    expect(attr(file, 'src')).toBeUndefined();
    expect(attr(ftp, 'src')).toBeUndefined();
    expect(attr(blob, 'src')).toBeUndefined();
    // A UNC path in a URL is scheme-relative: a remote host, loaded only as https and only when allowed.
    expect(attr(unc, 'src')).toBe('https://server/share/x.png');
  });

  it('blocks remote images and counts them until remote content is allowed, then loads them as https', () => {
    const md = '![r](https://example.com/a.png) ![h](http://example.com/b.png) <img src="//example.com/c.png">';
    const blocked = render(md, { resourceBase: BASE, remoteAllowed: false });
    expect(blocked.remoteBlocked).toBe(3);
    expect(find(blocked.elements, 'img').map((i) => attr(i, 'data-folio-remote-src'))).toEqual(['https://example.com/a.png', 'http://example.com/b.png', '//example.com/c.png']);
    const allowed = render(md, { resourceBase: BASE, remoteAllowed: true });
    expect(allowed.remoteBlocked).toBe(0);
    expect(find(allowed.elements, 'img').map((i) => attr(i, 'src'))).toEqual(['https://example.com/a.png', 'https://example.com/b.png', 'https://example.com/c.png']);
  });

  it('never loads Folio hosts as remote images', () => {
    const [app, other] = imgs('![a](https://app.folio.invalid/editor.html) ![b](https://doc-ffffffffffffffff.folio.invalid/x.png)', { resourceBase: BASE, remoteAllowed: true });
    expect(attr(app, 'src')).toBeUndefined();
    expect(attr(other, 'src')).toBeUndefined();
  });

  it('ignores a resource base of the wrong shape', () => {
    const [a] = imgs('![a](x.png)', { resourceBase: 'https://evil.test/', remoteAllowed: false });
    expect(attr(a, 'src')).toBeUndefined();
  });
});
