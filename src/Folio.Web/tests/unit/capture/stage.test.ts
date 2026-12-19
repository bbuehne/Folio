// @vitest-environment jsdom
// The capture surface's stage (folio-5ct, ADR 0621 second amendment): pairs what the preview drew with the requested blocks,
// reports the size the surface needs, and shows one block at a time with the step's marker colour. The renderer is a stub that
// writes the DOM the preview would (jsdom lays nothing out, so boxes are stubbed).
import { afterEach, describe, expect, it } from 'vitest';
import { markerColor } from '../../../src/capture/marker';
import type { CaptureRendered, CaptureShown } from '../../../src/capture/protocol';
import { CaptureStage, STAGE_MARGIN } from '../../../src/capture/stage';

window.scrollTo = () => undefined; // jsdom does not implement it

afterEach(() => {
  document.body.replaceChildren();
});

function box(el: Element, x: number, y: number, width: number, height: number): void {
  const rect = new DOMRect(x, y, width, height);
  el.getBoundingClientRect = () => rect;
  el.getClientRects = () => Object.assign([rect], { item: () => rect });
}

const INLINE = '<p><span class="folio-math" data-folio-block="math" data-folio-block-state="done" aria-label="x"><span class="katex-html"><span class="g">x</span></span></span></p>';
const DISPLAY = '<div class="folio-math" data-folio-block="math" data-folio-display="block" data-folio-block-state="done" aria-label="y"><span class="katex-html"><span class="g">y</span></span></div>';
const MERMAID = '<div class="folio-mermaid" data-folio-block="mermaid" data-folio-block-state="done"><pre><code>graph TD</code></pre><svg xmlns="http://www.w3.org/2000/svg"></svg></div>';
const FAILED = '<div class="folio-vega folio-block-error" data-folio-block="vega" data-folio-block-state="error"><span class="folio-block-error-title">Vega error</span></div>';

function setup(html: string, layout?: (article: Element) => void): { stage: CaptureStage; posted: (CaptureRendered | CaptureShown)[]; pane: HTMLElement; marker: HTMLElement; rendered: string[] } {
  const pane = document.createElement('div');
  const marker = document.createElement('div');
  document.body.append(marker, pane);
  const posted: (CaptureRendered | CaptureShown)[] = [];
  const rendered: string[] = [];
  const stage = new CaptureStage({
    window,
    pane,
    marker,
    render: (markdown) => {
      rendered.push(markdown);
      const article = document.createElement('article');
      article.className = 'folio-markdown';
      article.innerHTML = html;
      pane.replaceChildren(article);
      layout?.(article);
      return Promise.resolve();
    },
    post: (m) => posted.push(m),
    nextPaint: () => Promise.resolve(),
  });
  return { stage, posted, pane, marker, rendered };
}

describe('CaptureStage', () => {
  it('pairs drawn blocks by order and kind, and asks for room for the widest and tallest', async () => {
    const { stage, posted, pane, rendered } = setup(INLINE + DISPLAY + MERMAID + FAILED, (article) => {
      box(article, 16, 16, 700, 900);
      box(article.querySelectorAll('.g')[0] ?? article, 50, 40, 20, 18);
      box(article.querySelectorAll('.g')[1] ?? article, 300, 100, 80, 40);
      box(article.querySelector('svg') ?? article, 48, 200, 760, 500);
    });

    await stage.handle({
      type: 'render',
      seq: 4,
      contentWidth: 700,
      blocks: [
        { kind: 'math', source: 'x', display: false },
        { kind: 'math', source: 'y', display: true },
        { kind: 'mermaid', source: 'graph TD', display: true },
        { kind: 'vega', source: '{', display: true, language: 'vega' },
      ],
    });

    expect(rendered[0]).toContain('$x$');
    expect(pane.style.getPropertyValue('--folio-capture-width')).toBe('700px');
    expect(posted).toEqual([
      { type: 'rendered', seq: 4, blocks: [true, true, true, false], neededWidth: 48 + 760 + STAGE_MARGIN, neededHeight: 500 + 2 * STAGE_MARGIN },
    ]);
  });

  it('offers no block when what was drawn does not pair with what was asked', async () => {
    const { stage, posted } = setup(INLINE + DISPLAY);
    await stage.handle({ type: 'render', seq: 1, blocks: [{ kind: 'math', source: 'x', display: false }] });
    expect((posted[0] as CaptureRendered).blocks).toEqual([false]);
  });

  it('refuses a formula that came out inline when display was asked', async () => {
    const { stage, posted } = setup(INLINE);
    await stage.handle({ type: 'render', seq: 1, blocks: [{ kind: 'math', source: 'x', display: true }] });
    expect((posted[0] as CaptureRendered).blocks).toEqual([false]);
  });

  it('shows a block with the step marker and reports its box; a stale seq or a failed block has none', async () => {
    const { stage, posted, marker } = setup(DISPLAY + FAILED, (article) => {
      box(article.querySelector('.g') ?? article, 48, 40, 80, 40);
    });
    await stage.handle({
      type: 'render',
      seq: 2,
      blocks: [
        { kind: 'math', source: 'y', display: true },
        { kind: 'vega', source: '{', display: true },
      ],
    });

    await stage.handle({ type: 'show', seq: 2, index: 0, step: 3 });
    expect(marker.style.background).toBe(markerColor(3));
    expect(posted[1]).toEqual({
      type: 'shown', seq: 2, index: 0, step: 3, box: { x: 44, y: 36, width: 88, height: 48 }, viewportWidth: window.innerWidth, viewportHeight: window.innerHeight,
    });

    await stage.handle({ type: 'show', seq: 2, index: 1, step: 4 });
    expect((posted[2] as CaptureShown).box).toBeNull();
    await stage.handle({ type: 'show', seq: 1, index: 0, step: 5 });
    expect((posted[3] as CaptureShown).box).toBeNull();
    expect(marker.style.background).toBe(markerColor(5));
  });

  it('runs messages one after another', async () => {
    const { stage, posted } = setup(DISPLAY);
    const render = stage.handle({ type: 'render', seq: 1, blocks: [{ kind: 'math', source: 'y', display: true }] });
    const show = stage.handle({ type: 'show', seq: 1, index: 0, step: 0 });
    await Promise.all([render, show]);
    expect(posted.map((m) => m.type)).toEqual(['rendered', 'shown']);
  });
});
