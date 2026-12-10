// The render worker's work (folio-7aq.14): runs in the node environment, so it proves the worker
// code needs no DOM (ADR 0213).
import { describe, expect, it } from 'vitest';
import { attributeOf, blockKey, type Block, type LightNode } from '../../../src/render/blocks';
import { countLines, MarkdownRenderer } from '../../../src/render/renderer';
import { isSafeHref, urlScheme } from '../../../src/render/urlPolicy';
import { readFixture } from '../markdown/helpers';

function tags(node: LightNode | undefined, out: string[] = []): string[] {
  if (node?.t !== 'e') return out;
  out.push(node.tag);
  for (const child of node.children) tags(child, out);
  return out;
}

function attr(node: LightNode | undefined, name: string): string | undefined {
  if (node?.t !== 'e') return undefined;
  return node.attrs.find(([n]) => n === name)?.[1];
}

function find(node: LightNode | undefined, tag: string): LightNode[] {
  if (node?.t !== 'e') return [];
  return [...(node.tag === tag ? [node] : []), ...node.children.flatMap((c) => find(c, tag))];
}

const elements = (blocks: readonly Block[]): Block[] => blocks.filter((b) => b.node?.t === 'e' || (b.node === undefined && b.line !== null));

describe('MarkdownRenderer', () => {
  it('renders every top-level block with a node and its source position on the first render', () => {
    const text = readFixture('kitchen-sink.md');
    const r = new MarkdownRenderer().render({ id: 1, text, baseId: null });
    expect(r.error).toBeUndefined();
    expect(r.lineCount).toBe(countLines(text));
    expect(r.blocks.length).toBeGreaterThan(20);
    expect(r.blocks.every((b) => b.node !== undefined)).toBe(true);
    const h1 = r.blocks.find((b) => b.node?.t === 'e' && b.node.tag === 'h1');
    expect(h1?.line).toBe(7); // after the front matter
    expect(attr(h1?.node, 'id')).toBe('user-content-kitchen-sink');
    expect(attr(h1?.node, 'data-source-start')).toBe('7');
  });

  // folio-7aq.5 replaced the interim policy (raw HTML dropped, every image blocked, ADR 0216) with the
  // sanitizer and the content policy (ADR 0230 to 0234); this test now pins the new behaviour.
  it('keeps sanitized raw HTML and blocks images the content policy does not allow (no folder, no remote)', () => {
    const r = new MarkdownRenderer().render({ id: 1, text: readFixture('kitchen-sink.md'), baseId: null });
    const all = r.blocks.flatMap((b) => tags(b.node));
    expect(all).not.toContain('iframe');
    expect(all).not.toContain('script');
    const spans = r.blocks.flatMap((b) => find(b.node, 'span'));
    expect(spans.map((s) => attr(s, 'style'))).toContain('color: crimson');
    const images = r.blocks.flatMap((b) => find(b.node, 'img'));
    expect(images.length).toBeGreaterThan(0);
    for (const img of images) {
      expect(attr(img, 'src')).toBeUndefined();
      expect(attr(img, 'onerror')).toBeUndefined();
      expect(attr(img, 'class')).toContain('folio-blocked-image');
    }

    expect(r.remoteBlocked).toBe(1);
  });

  it('sends only changed blocks when the page names a base the worker still knows', () => {
    const renderer = new MarkdownRenderer();
    const text = readFixture('kitchen-sink.md');
    const first = renderer.render({ id: 1, text, baseId: null });
    const edited = text.replace('A blockquote', 'A changed blockquote');
    const second = renderer.render({ id: 2, text: edited, baseId: 1 });
    const sent = second.blocks.filter((b) => b.node !== undefined);
    expect(sent).toHaveLength(1);
    expect(tags(sent[0]?.node)[0]).toBe('blockquote');
    expect(second.blocks.map((b) => b.key).filter((k) => !first.blocks.some((f) => f.key === k))).toEqual([sent[0]?.key]);
  });

  it('sends every node for an unknown base', () => {
    const renderer = new MarkdownRenderer();
    renderer.render({ id: 1, text: '# a\n\nb\n', baseId: null });
    const r = renderer.render({ id: 2, text: '# a\n\nb\n', baseId: 99 });
    expect(r.blocks.every((b) => b.node !== undefined)).toBe(true);
  });

  it('forgets old bases (only the last four results are remembered)', () => {
    const renderer = new MarkdownRenderer();
    for (let id = 1; id <= 6; id++) renderer.render({ id, text: 'same\n', baseId: null });
    expect(renderer.render({ id: 7, text: 'same\n', baseId: 1 }).blocks.every((b) => b.node !== undefined)).toBe(true);
    expect(renderer.render({ id: 8, text: 'same\n', baseId: 6 }).blocks.every((b) => b.node === undefined)).toBe(true);
  });

  it('keeps the keys of blocks that only moved in the source (positions are block-relative)', () => {
    const renderer = new MarkdownRenderer();
    const a = renderer.render({ id: 1, text: 'para one\n\n- x\n- y\n\n```\ncode\n```\n', baseId: null });
    const b = renderer.render({ id: 2, text: '# new\n\npara one\n\n- x\n- y\n\n```\ncode\n```\n', baseId: null });
    const keysA = elements(a.blocks).map((x) => x.key);
    const keysB = elements(b.blocks).map((x) => x.key);
    expect(keysB.slice(1)).toEqual(keysA);
    expect(elements(b.blocks)[1]?.line).toBe(3);
    expect(elements(a.blocks)[0]?.line).toBe(1);
  });

  it('gives different keys to blocks whose inner positions differ', () => {
    const k1 = blockKey(lightOf('- a\n- b\n'));
    const k2 = blockKey(lightOf('- a\n\n- b\n')); // loose list: different structure and positions
    expect(k1).not.toBe(k2);
  });

  it('counts lines the way Monaco does', () => {
    expect(countLines('')).toBe(1);
    expect(countLines('a')).toBe(1);
    expect(countLines('a\n')).toBe(2);
    expect(countLines('a\r\nb\rc\nd')).toBe(4);
  });

  it('renders the long fixture', () => {
    const r = new MarkdownRenderer().render({ id: 1, text: readFixture('long-document.md'), baseId: null });
    expect(r.error).toBeUndefined();
    expect(r.blocks.length).toBeGreaterThan(500);
  });
});

function lightOf(markdown: string): LightNode {
  const r = new MarkdownRenderer().render({ id: 1, text: markdown, baseId: null });
  const node = r.blocks.find((b) => b.node?.t === 'e')?.node;
  if (node === undefined) throw new Error('no block');
  return node;
}

describe('attributeOf', () => {
  it('maps hast properties to HTML attributes', () => {
    expect(attributeOf('className', ['a', 'b'])).toEqual(['class', 'a b']);
    expect(attributeOf('dataSourceStart', 3)).toEqual(['data-source-start', '3']);
    expect(attributeOf('htmlFor', 'x')).toEqual(['for', 'x']);
    expect(attributeOf('ariaHidden', 'true')).toEqual(['aria-hidden', 'true']);
    expect(attributeOf('disabled', true)).toEqual(['disabled', '']);
    expect(attributeOf('checked', false)).toBeNull();
    expect(attributeOf('title', undefined)).toBeNull();
    expect(attributeOf('width', Number.NaN)).toBeNull();
  });
});

describe('URL policy in the worker', () => {
  function rendered(markdown: string): LightNode[] {
    const r = new MarkdownRenderer().render({ id: 1, text: markdown, baseId: null });
    return r.blocks.flatMap((b) => (b.node === undefined ? [] : [b.node]));
  }

  it('keeps http, https, mailto, fragment and relative link targets', () => {
    const links = rendered('[a](https://x.test) [b](http://x.test) [c](mailto:me@x.test) [d](#top) [e](other.md)').flatMap((n) => find(n, 'a'));
    expect(links.map((l) => attr(l, 'href'))).toEqual(['https://x.test', 'http://x.test', 'mailto:me@x.test', '#top', 'other.md']);
  });

  it('removes other schemes from href', () => {
    const links = rendered('[a](javascript:alert(1)) [b](data:text/html,x) [c](file:///c:/x) [d](<java\tscript:alert(1)>)').flatMap((n) => find(n, 'a'));
    // micromark percent-encodes the tab (`java%09script:`); the sanitizer's protocol check reads that as an
    // unknown scheme and removes it too (folio-7aq.5: stricter than the interim policy, which kept it).
    expect(links.map((l) => attr(l, 'href'))).toEqual([undefined, undefined, undefined, undefined]);
    expect(urlScheme('java%09script:alert(1)')).toBeNull();
  });

  it('keeps inline data images and blocks remote and relative images without a policy', () => {
    const imgs = rendered('![a](data:image/png;base64,AAAA) ![b](https://x.test/i.png) ![c](images/local.png)').flatMap((n) => find(n, 'img'));
    expect(attr(imgs[0], 'src')).toBe('data:image/png;base64,AAAA');
    expect(attr(imgs[1], 'src')).toBeUndefined();
    expect(attr(imgs[1], 'data-folio-remote-src')).toBe('https://x.test/i.png');
    expect(attr(imgs[1], 'title')).toBe('Remote image not loaded: https://x.test/i.png');
    expect(attr(imgs[2], 'src')).toBeUndefined();
    expect(attr(imgs[2], 'data-folio-blocked-src')).toBe('images/local.png');
    expect(attr(imgs[2], 'title')).toBe('Save the document to show relative images: images/local.png');
  });

  it('reads schemes the way a browser does', () => {
    expect(urlScheme(' JavaScript:x')).toBe('javascript');
    expect(urlScheme('ja\nva\tscript:x')).toBe('javascript');
    expect(urlScheme('a/b:c')).toBeNull();
    expect(isSafeHref('HTTPS://x')).toBe(true);
    expect(isSafeHref('vbscript:x')).toBe(false);
  });
});
