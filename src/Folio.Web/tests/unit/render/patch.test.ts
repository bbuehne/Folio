// @vitest-environment jsdom
// jsdom, not happy-dom: DOMPurify (which `buildNode` runs, ADR 0230) refuses to sanitize in place under
// happy-dom 21 (its Node.prototype nodeName getter does not report the element name), and DOMPurify's own
// tests run on jsdom.
import { beforeEach, describe, expect, it } from 'vitest';
import type { Block, LightNode } from '../../../src/render/blocks';
import { buildNode, currentInertDocumentForTest, INERT_DOCUMENT_BLOCKS, MissingBlockError, type MountedBlock, patchBlocks } from '../../../src/render/patch';
import { MarkdownRenderer } from '../../../src/render/renderer';

let root: HTMLElement;
let renderer: MarkdownRenderer;
let mounted: MountedBlock[];
let lastId: number | null;
let nextId: number;

beforeEach(() => {
  document.body.replaceChildren();
  root = document.createElement('article');
  document.body.append(root);
  renderer = new MarkdownRenderer();
  mounted = [];
  lastId = null;
  nextId = 1;
});

/** Renders like the preview does: with the previous result as the base. */
function render(text: string): ReturnType<typeof patchBlocks>['stats'] {
  const id = nextId++;
  const r = renderer.render({ id, text, baseId: lastId });
  const result = patchBlocks(root, mounted, r.blocks);
  mounted = result.mounted;
  lastId = id;
  return result.stats;
}

const elementChildren = (): Element[] => [...root.children];
const starts = (): string[] => [...root.querySelectorAll('[data-source-start]')].map((e) => e.getAttribute('data-source-start') ?? '');

const doc = ['# Title', '', 'First paragraph.', '', '- a', '- b', '', '```js', 'x = 1', '```', '', 'Last paragraph.', ''].join('\n');

describe('patchBlocks', () => {
  it('builds the initial content from the worker blocks', () => {
    const stats = render(doc);
    expect(elementChildren().map((e) => e.tagName.toLowerCase())).toEqual(['h1', 'p', 'ul', 'pre', 'p']);
    expect(root.querySelector('h1')?.id).toBe('user-content-title');
    expect(stats.created).toBe(mounted.length);
    expect(stats.reused).toBe(0);
  });

  it('rebuilds only the edited block and keeps every other node', () => {
    render(doc);
    const before = elementChildren();
    const stats = render(doc.replace('First paragraph.', 'First paragraph, edited.'));
    const after = elementChildren();
    expect(after[1]?.textContent).toBe('First paragraph, edited.');
    expect(after[1]).not.toBe(before[1]);
    for (const i of [0, 2, 3, 4]) expect(after[i]).toBe(before[i]);
    expect(stats.created).toBe(1);
    expect(stats.removed).toBe(1);
  });

  it('re-numbers the source positions of blocks after the edit without rebuilding them', () => {
    render(doc);
    const list = elementChildren()[2];
    render(doc.replace('First paragraph.', 'First\nparagraph.'));
    expect(elementChildren()[2]).toBe(list);
    expect(list?.getAttribute('data-source-start')).toBe('6');
    expect(list?.querySelector('li')?.getAttribute('data-source-start')).toBe('6');
    const fresh = new MarkdownRenderer().render({ id: 1, text: doc.replace('First paragraph.', 'First\nparagraph.'), baseId: null });
    const expected = document.createElement('div');
    for (const b of fresh.blocks) if (b.node !== undefined) expected.append(buildNode(document, b.node));
    expect(starts()).toEqual([...expected.querySelectorAll('[data-source-start]')].map((e) => e.getAttribute('data-source-start') ?? ''));
    expect(root.innerHTML).toBe(expected.innerHTML);
  });

  it('keeps every block when a block is inserted at the top', () => {
    render(doc);
    const before = elementChildren();
    const stats = render(`Intro.\n\n${doc}`);
    const after = elementChildren();
    expect(after).toHaveLength(before.length + 1);
    expect(after.slice(1)).toEqual(before);
    expect(stats.created).toBe(1);
    expect(stats.shifted).toBeGreaterThanOrEqual(before.length);
  });

  it('moves blocks that were reordered instead of rebuilding them', () => {
    render('alpha\n\nbeta\n\ngamma\n');
    const [a, b, c] = elementChildren();
    const stats = render('gamma\n\nalpha\n\nbeta\n');
    expect(elementChildren()).toEqual([c, a, b]);
    expect(stats.created).toBe(0);
  });

  it('clones a block the worker did not send when the page holds one with the same key', () => {
    render('same\n\nother\n');
    const stats = render('same\n\nother\n\nsame\n');
    expect(elementChildren().map((e) => e.textContent)).toEqual(['same', 'other', 'same']);
    // The new paragraph and the newline text node before it both have known keys: copied, not sent.
    expect(stats.created).toBe(0);
    expect(stats.cloned).toBe(2);
    expect(elementChildren()[2]?.getAttribute('data-source-start')).toBe('5');
  });

  it('refuses a block it cannot find and leaves the DOM untouched', () => {
    render('one\n');
    const html = root.innerHTML;
    const missing: Block[] = [{ key: 'nope', line: 1, offset: 0 }];
    expect(() => patchBlocks(root, mounted, missing)).toThrow(MissingBlockError);
    expect(root.innerHTML).toBe(html);
  });

  it('empties the content for an empty document', () => {
    render(doc);
    render('');
    expect(root.childNodes).toHaveLength(0);
  });

  it('matches a from-scratch rendering after a series of edits', () => {
    const steps = [doc, doc.replace('- b', '- b\n- c'), `> quote\n\n${doc}`, doc.replace('# Title', '## Title'), 'x\n'];
    for (const step of steps) {
      render(step);
      const fresh = new MarkdownRenderer().render({ id: 1, text: step, baseId: null });
      const expected = document.createElement('div');
      for (const b of fresh.blocks) if (b.node !== undefined) expected.append(buildNode(document, b.node));
      expect(root.innerHTML).toBe(expected.innerHTML);
    }
  });
});

describe('buildNode', () => {
  const el = (tag: string, attrs: [string, string][], children: LightNode[] = []): LightNode => ({ t: 'e', tag, attrs, children });

  it('never creates script-capable elements or handlers', () => {
    const node = buildNode(document, el('div', [], [el('script', [], [{ t: 'x', text: 'alert(1)' }]), el('iframe', [['src', 'https://x.test']])])) as Element;
    expect(node.querySelector('script, iframe')).toBeNull();
    expect(node.textContent).toBe('alert(1)');
  });

  // folio-7aq.5 (ADR 0230, 0231): `style` is now allowed through the style filter (SPEC 4.1 colored text);
  // handlers and unsafe URLs are still dropped, and image sources follow the content policy.
  it('drops on* handlers and unsafe URLs and keeps only filtered style', () => {
    const a = buildNode(document, el('a', [['href', 'javascript:alert(1)'], ['onclick', 'x()'], ['style', 'color:red'], ['title', 't']])) as Element;
    expect(a.getAttributeNames().sort()).toEqual(['style', 'title']);
    expect(a.getAttribute('style')).toBe('color: red');
    const remoteCss = buildNode(document, el('span', [['style', 'background:url(https://x.test/a.png)']])) as Element;
    expect(remoteCss.getAttribute('style')).toBeNull();
    const ok = buildNode(document, el('a', [['href', 'https://x.test']])) as Element;
    expect(ok.getAttribute('href')).toBe('https://x.test');
    const img = buildNode(document, el('img', [['src', 'https://x.test/i.png'], ['alt', 'a']])) as Element;
    expect(img.getAttribute('src')).toBeNull();
    const allowed = buildNode(document, el('img', [['src', 'https://x.test/i.png']]), { remoteAllowed: true }) as Element;
    expect(allowed.getAttribute('src')).toBe('https://x.test/i.png');
    const inline = buildNode(document, el('img', [['src', 'data:image/png;base64,AA']])) as Element;
    expect(inline.getAttribute('src')).toBe('data:image/png;base64,AA');
  });
});

describe('inert document rotation (folio-8gx.1, ADR 0802)', () => {
  // DOMPurify leaves a NodeIterator registered on the inert document per sanitize; Chromium walks all of them for
  // every node adopted out of it, so one document for the page's lifetime made a first render quadratic in blocks.
  it('builds at most INERT_DOCUMENT_BLOCKS blocks in one inert document, then starts a new one', () => {
    const light: LightNode = { t: 'e', tag: 'p', attrs: [], children: [{ t: 'x', text: 'x' }] };
    const documents = new Set<Document>();
    const total = INERT_DOCUMENT_BLOCKS * 3 + 1;
    for (let i = 0; i < total; i++) {
      const node = buildNode(document, light);
      expect(node.ownerDocument).toBe(document);
      const inert = currentInertDocumentForTest();
      expect(inert).toBeDefined();
      expect(inert).not.toBe(document);
      documents.add(inert as Document);
    }

    expect(documents.size).toBeGreaterThanOrEqual(3);
    expect(documents.size).toBeLessThanOrEqual(5);
  });
});
