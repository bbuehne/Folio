// @vitest-environment jsdom
// Copy as rich text, pictures of formulas, diagrams, charts and maps (folio-u6y.6, ADR 0621 amendment), page side: which live
// blocks the page reports for the host to capture and with what rectangle (jsdom lays nothing out, so boxes are stubbed),
// the placeholders that stand for them in the HTML and RTF, and the selection highlight held off them until the host is done.
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { BLOCK_PICTURE_TOKEN, CAPTURE_ATTRIBUTE, MAX_PICTURE_BLOCKS, measureBlock, pictureBox } from '../../../src/clipboard/blockPictures';
import { CAPTURE_HOLD_MS, RichCopy } from '../../../src/clipboard/richCopy';

const POLICY: ContentPolicy = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };
const NONCE = '0123456789abcdef0123456789abcdef';

afterEach(() => {
  document.body.replaceChildren();
  window.getSelection()?.removeAllRanges();
  Reflect.deleteProperty(document, 'elementFromPoint');
  vi.useRealTimers();
});

/** Stubs an element's box (viewport CSS pixels). */
function box(el: Element, x: number, y: number, width: number, height: number, lines = 1): void {
  const rect = new DOMRect(x, y, width, height);
  el.getBoundingClientRect = () => rect;
  el.getClientRects = () => {
    const list = Array.from({ length: lines }, () => rect);
    return Object.assign(list, { item: (i: number) => list[i] ?? null });
  };
}

/** The preview pane (a scroll container 600 x 400 at the window's origin) and its article. */
function pane(html: string): { root: HTMLElement; article: HTMLElement } {
  const root = document.createElement('div');
  root.id = 'folio-preview';
  root.style.overflow = 'auto';
  const article = document.createElement('article');
  article.className = 'folio-markdown';
  article.innerHTML = html;
  root.append(article);
  document.body.append(root);
  box(root, 0, 0, 600, 400);
  Object.defineProperty(root, 'clientWidth', { value: 600 });
  Object.defineProperty(root, 'clientHeight', { value: 400 });
  return { root, article };
}

const INLINE_MATH =
  '<p>Area <span class="folio-math" data-folio-block="math" data-folio-display="inline" data-folio-block-state="done" aria-label="\\pi r^2">' +
  '<span class="katex"><span class="katex-mathml">pi r 2</span><span class="katex-html"><span class="base">πr²</span></span></span></span> here</p>';
const MERMAID =
  '<div class="folio-mermaid" data-folio-block="mermaid" data-folio-block-state="done"><pre class="folio-mermaid-source"><code>graph TD\n  A --&gt; B\n</code></pre>' +
  '<svg xmlns="http://www.w3.org/2000/svg"><text>A</text></svg></div>';

function parts(article: HTMLElement): { math: Element; glyphs: Element; diagram: Element; svg: Element } {
  const math = article.querySelector('[data-folio-block="math"]');
  const glyphs = article.querySelector('.katex-html .base');
  const diagram = article.querySelector('[data-folio-block="mermaid"]');
  const svg = article.querySelector('svg');
  if (math === null || glyphs === null || diagram === null || svg === null) throw new Error('fixture');
  return { math, glyphs, diagram, svg };
}

describe('pictureBox and measureBlock', () => {
  it('reports a formula by its glyphs with a margin, and a diagram by its drawing', () => {
    const { article } = pane(INLINE_MATH + MERMAID);
    const { math, glyphs, diagram, svg } = parts(article);
    box(math, 40, 10, 50, 20);
    box(glyphs, 42, 12, 30, 16);
    box(diagram, 0, 60, 600, 200); // the full-width block
    box(svg, 150, 70, 300, 180); // the drawing in it

    expect(pictureBox(math)).toEqual({ x: 41, y: 11, width: 32, height: 18 });
    expect(pictureBox(diagram)).toEqual({ x: 150, y: 70, width: 300, height: 180 });
    expect(measureBlock(math, window)).toEqual({ x: 41, y: 11, width: 32, height: 18 });
    expect(measureBlock(diagram, window)).toEqual({ x: 150, y: 70, width: 300, height: 180 });
  });

  it('skips a block that is pending, an error box, detached or has nothing drawn', () => {
    const { article } = pane(INLINE_MATH + MERMAID);
    const { math, glyphs, diagram, svg } = parts(article);
    box(glyphs, 42, 12, 30, 16);
    box(svg, 150, 70, 300, 180);

    math.setAttribute('data-folio-block-state', 'pending');
    expect(measureBlock(math, window)).toBeNull();
    diagram.classList.add('folio-block-error');
    expect(measureBlock(diagram, window)).toBeNull();
    diagram.classList.remove('folio-block-error');
    diagram.remove();
    expect(measureBlock(diagram, window)).toBeNull();

    math.setAttribute('data-folio-block-state', 'done');
    box(glyphs, 42, 12, 0, 0); // jsdom's own answer: nothing laid out
    expect(measureBlock(math, window)).toBeNull();
  });

  it('skips a block not wholly inside the window or the scrolling pane', () => {
    const { article } = pane(INLINE_MATH + MERMAID);
    const { diagram, svg } = parts(article);
    box(svg, 150, 300, 300, 180); // runs past the pane's bottom (400)
    expect(measureBlock(diagram, window)).toBeNull();
    box(svg, -10, 10, 300, 180); // left of the window
    expect(measureBlock(diagram, window)).toBeNull();
    box(svg, 150, 210, 300, 180); // just inside
    expect(measureBlock(diagram, window)).not.toBeNull();
  });

  it('skips an inline formula broken over two lines', () => {
    const { article } = pane(INLINE_MATH + MERMAID);
    const { math, glyphs } = parts(article);
    box(glyphs, 42, 12, 30, 16);
    box(math, 40, 10, 500, 40, 2);
    expect(measureBlock(math, window)).toBeNull();
  });

  it('skips a block something else covers, but not one under its own page', () => {
    const { root, article } = pane(INLINE_MATH + MERMAID);
    const { diagram, svg } = parts(article);
    box(svg, 150, 70, 300, 180);
    const bar = document.createElement('div');
    root.append(bar);
    const hits = vi.fn((x: number, y: number): Element | null => (x < 160 && y < 80 ? bar : svg));
    Object.defineProperty(document, 'elementFromPoint', { value: hits, configurable: true });
    expect(measureBlock(diagram, window)).toBeNull(); // the find bar over its top-left corner

    hits.mockImplementation((x: number, y: number) => (x < 160 && y < 80 ? article : svg));
    expect(measureBlock(diagram, window)).not.toBeNull(); // the page behind it
  });
});

describe('RichCopy.selectionWithPictures', () => {
  function copyOf(root: HTMLElement, zoom = 1): RichCopy {
    return new RichCopy({
      window,
      previewRoot: root,
      currentDocId: () => 'd1',
      policy: () => POLICY,
      nonce: () => NONCE,
      contentZoom: () => zoom,
      nextPaint: () => Promise.resolve(),
    });
  }

  function selectAll(node: Node): void {
    const range = document.createRange();
    range.selectNodeContents(node);
    const selection = window.getSelection();
    selection?.removeAllRanges();
    selection?.addRange(range);
  }

  it('lists the visible blocks with tokens, boxes and the 100 % paste size, and puts placeholders in the HTML and RTF', async () => {
    const { root, article } = pane(INLINE_MATH + MERMAID);
    const { glyphs, svg } = parts(article);
    box(glyphs, 42, 12, 30, 16);
    box(svg, 150, 70, 300, 180);
    selectAll(article);

    const result = await copyOf(root, 2).selectionWithPictures('d1');

    expect(result.blocks).toEqual([
      { token: `folio-block-picture-${NONCE}-0`, kind: 'math', source: '$\\pi r^2$', display: false, x: 41, y: 11, width: 32, height: 18, pasteWidth: 16, pasteHeight: 9 },
      { token: `folio-block-picture-${NONCE}-1`, kind: 'mermaid', source: 'graph TD\n  A --> B', display: true, x: 150, y: 70, width: 300, height: 180, pasteWidth: 150, pasteHeight: 90 },
    ]);
    expect(result.viewportWidth).toBe(window.innerWidth);
    expect(result.viewportHeight).toBe(window.innerHeight);
    for (const block of result.blocks ?? []) expect(block.token).toMatch(BLOCK_PICTURE_TOKEN);
    const copied = document.createElement('template');
    copied.innerHTML = result.html;
    const [inline, diagramImg] = [...copied.content.querySelectorAll('img')];
    expect(inline?.parentElement?.localName).toBe('p');
    expect(copied.content.querySelector('p')?.textContent).toBe('Area  here');
    expect(Object.fromEntries([...(inline?.attributes ?? [])].map((a) => [a.name, a.value]))).toEqual({
      src: `folio-block-picture-${NONCE}-0`,
      alt: '$\\pi r^2$',
      width: '16',
      height: '9',
      style: 'vertical-align:middle',
    });
    expect(diagramImg?.parentElement?.localName).toBe('div');
    expect(diagramImg?.getAttribute('alt')).toBe('graph TD\n  A --> B');
    expect([diagramImg?.getAttribute('width'), diagramImg?.getAttribute('height')]).toEqual(['150', '90']);
    expect(copied.content.querySelector('pre, code')).toBeNull();
    expect(result.rtf).toContain(`Area {\\*\\folioblock folio-block-picture-${NONCE}-0} here`);
    expect(result.rtf).toContain(`{\\*\\folioblock folio-block-picture-${NONCE}-1}`);
    // The text is the source either way: the host may still fall back to it.
    expect(result.text).toContain('Area $\\pi r^2$ here');
    expect(result.text).toContain('graph TD\n  A --> B');
  });

  it('keeps the source of a block it cannot picture', async () => {
    const { root, article } = pane(INLINE_MATH + MERMAID);
    const { glyphs, svg } = parts(article);
    box(glyphs, 42, 12, 30, 16);
    box(svg, 150, 300, 300, 180); // scrolled partly out of the pane
    selectAll(article);

    const result = await copyOf(root).selectionWithPictures('d1');

    expect(result.blocks?.map((b) => b.kind)).toEqual(['math']);
    expect(result.html).toContain('<pre style="');
    expect(result.html).toContain('<code>graph TD\n  A --&gt; B</code></pre>');
  });

  it('holds the selection highlight off the blocks until the host is done, or the hold runs out', async () => {
    vi.useFakeTimers();
    const { root, article } = pane(INLINE_MATH + MERMAID);
    const { math, glyphs, diagram, svg } = parts(article);
    box(glyphs, 42, 12, 30, 16);
    box(svg, 150, 70, 300, 180);
    selectAll(article);
    const copy = copyOf(root);

    await copy.selectionWithPictures('d1');
    expect(math.hasAttribute(CAPTURE_ATTRIBUTE)).toBe(true);
    expect(diagram.hasAttribute(CAPTURE_ATTRIBUTE)).toBe(true);
    copy.captureDone('other');
    expect(copy.capturing).toHaveLength(2);
    copy.captureDone('d1');
    expect(math.hasAttribute(CAPTURE_ATTRIBUTE)).toBe(false);
    expect(diagram.hasAttribute(CAPTURE_ATTRIBUTE)).toBe(false);

    await copy.selectionWithPictures('d1');
    expect(copy.capturing).toHaveLength(2);
    vi.advanceTimersByTime(CAPTURE_HOLD_MS);
    expect(copy.capturing).toHaveLength(0);
    expect(math.hasAttribute(CAPTURE_ATTRIBUTE)).toBe(false);
    copy.dispose();
  });

  it('holds nothing when no block can be pictured, and answers like the plain selection', async () => {
    const { root, article } = pane(INLINE_MATH);
    selectAll(article); // nothing laid out: no box
    const copy = copyOf(root);

    const result = await copy.selectionWithPictures('d1');

    expect(result.blocks).toEqual([]);
    expect(copy.capturing).toHaveLength(0);
    expect({ ...result, blocks: undefined, viewportWidth: undefined, viewportHeight: undefined }).toEqual(copy.selection('d1'));
  });

  it('pictures nothing of a dark page: its pictures would be dark (folio-5ct)', async () => {
    const { root, article } = pane(INLINE_MATH + MERMAID);
    const { glyphs, svg } = parts(article);
    box(glyphs, 42, 12, 30, 16);
    box(svg, 150, 70, 300, 180);
    document.documentElement.setAttribute('data-folio-theme', 'dark');
    try {
      selectAll(article);
      const result = await copyOf(root).selectionWithPictures('d1');
      expect(result.blocks).toEqual([]);
      expect(result.html).toContain('<pre style="');
      expect(article.querySelectorAll(`[${CAPTURE_ATTRIBUTE}]`)).toHaveLength(0);
    } finally {
      document.documentElement.removeAttribute('data-folio-theme');
    }
  });

  it('with offscreen, lists every block with what the capture surface draws it from, a rectangle only where it is visible (folio-5ct)', async () => {
    const { root, article } = pane(INLINE_MATH + MERMAID);
    const { glyphs, svg } = parts(article);
    box(glyphs, 42, 12, 30, 16);
    box(svg, 150, 300, 300, 180); // scrolled partly out of the pane
    box(article, 0, 0, 1200, 2000);
    selectAll(article);

    const result = await copyOf(root, 2).selectionWithPictures('d1', true);

    expect(result.blocks).toEqual([
      {
        token: `folio-block-picture-${NONCE}-0`, kind: 'math', source: '$\\pi r^2$', display: false, renderSource: '\\pi r^2',
        x: 41, y: 11, width: 32, height: 18, pasteWidth: 16, pasteHeight: 9,
      },
      { token: `folio-block-picture-${NONCE}-1`, kind: 'mermaid', source: 'graph TD\n  A --> B', display: true, renderSource: 'graph TD\n  A --> B\n' },
    ]);
    expect(result.contentWidth).toBe(600);
    // The off-screen block is a placeholder without a size; the host gives it the surface's.
    const copied = document.createElement('template');
    copied.innerHTML = result.html;
    const diagramImg = copied.content.querySelectorAll('img')[1];
    expect(diagramImg?.getAttribute('src')).toBe(`folio-block-picture-${NONCE}-1`);
    expect(diagramImg?.hasAttribute('width')).toBe(false);
    expect(copied.content.querySelector('pre')).toBeNull();
    // Only the block cut from the page is held out of the highlight.
    expect([...article.querySelectorAll(`[${CAPTURE_ATTRIBUTE}]`)].map((el) => el.getAttribute('data-folio-block'))).toEqual(['math']);
  });

  it('with offscreen, offers at most 64 blocks; later ones keep their source', async () => {
    const many = Array.from({ length: 70 }, () => INLINE_MATH).join('');
    const { root, article } = pane(many);
    selectAll(article);
    const result = await copyOf(root).selectionWithPictures('d1', true);
    expect(result.blocks).toHaveLength(MAX_PICTURE_BLOCKS);
    expect(result.text.match(/\$\\pi r\^2\$/g)).toHaveLength(70);
    const copied = document.createElement('template');
    copied.innerHTML = result.html;
    expect(copied.content.querySelectorAll('img')).toHaveLength(64);
    expect(copied.content.querySelectorAll('code')).toHaveLength(6);
  });

  it('refuses another document', async () => {
    const { root } = pane(INLINE_MATH);
    await expect(copyOf(root).selectionWithPictures('other')).rejects.toMatchObject({ code: 'not_found' });
  });
});
