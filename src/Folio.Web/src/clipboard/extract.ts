/**
 * Copy as rich text, step 1 (folio-u6y.3, ADR 0620): the part of the rendered preview the user selected, as a detached
 * copy in an inert document.
 *
 * A range's `cloneContents()` alone loses context: selecting inside one list item gives the item's text without the `li`
 * and `ul`, inside a cell without the table. So each range's copy is wrapped in shallow copies of its common ancestor and
 * every ancestor up to (not including) the article, which is what browsers put on the clipboard too.
 *
 * What the clone cannot know is measured on the live nodes, in document order: the drawn size of each image, and the source
 * of each diagram, chart, map or formula block the range touches (a partly selected block keeps neither its hidden source
 * nor its label). `clean.ts` pairs them with the copies by order.
 *
 * Works on any DOM (Vitest runs it under jsdom); nothing here changes the live preview.
 */

/** The drawn size of a selected image, CSS pixels; absent when the image is not laid out (or under jsdom). */
export interface ImageSize {
  readonly width?: number;
  readonly height?: number;
}

/** What a selected rendered block stands for on the clipboard (ADR 0621). */
export interface BlockSource {
  /** `math`, `mermaid`, `vega`, `map` (`code` blocks keep their text and are not listed). */
  readonly kind: string;
  /** The source text: the TeX of a formula, the fence text of a diagram, chart or map. */
  readonly source: string;
  /** True for display math and every diagram, chart or map; false for inline math. */
  readonly display: boolean;
  /** The fence language of a chart or map (`vega-lite`, `geojson`...), when known. */
  readonly language?: string;
}

export interface ExtractedSelection {
  /** A `div` in an inert document holding the copies of every selected range, in order. */
  readonly root: HTMLElement;
  /** One entry per `img` in `root`, in document order. */
  readonly imageSizes: readonly ImageSize[];
  /** One entry per source-bearing block (`[data-folio-block]` other than `code`) in `root`, in document order. */
  readonly blocks: readonly BlockSource[];
  /** The live preview element of each entry of `blocks`, in the same order, for the host to picture it (folio-u6y.6). */
  readonly blockElements: readonly Element[];
}

/** Block kinds whose clipboard form is their source. */
export const SOURCE_BLOCK_KINDS = ['math', 'mermaid', 'vega', 'map'] as const;
const SOURCE_BLOCK_SELECTOR = SOURCE_BLOCK_KINDS.map((k) => `[data-folio-block="${k}"]`).join(',');

/** The source text of a live rendered block. */
export function blockSource(el: Element): BlockSource {
  const kind = el.getAttribute('data-folio-block') ?? '';
  if (kind === 'math') {
    const display = el.getAttribute('data-folio-display') === 'block' || el.localName === 'div';
    // A rendered formula carries its TeX as the accessible name (asyncBlocks.ts); an error box shows it in a code element.
    const label = el.getAttribute('aria-label');
    const tex = label ?? el.querySelector('.folio-block-error-source')?.textContent ?? el.textContent;
    return { kind, source: tex, display };
  }

  const source = el.querySelector(':scope > pre > code')?.textContent ?? el.querySelector(':scope > pre')?.textContent ?? '';
  const language = el.getAttribute('data-folio-lang');
  return language === null ? { kind, source, display: true } : { kind, source, display: true, language };
}

function measure(img: HTMLImageElement): ImageSize {
  // `width`/`height` of a laid-out image are its drawn size; an image that is not drawn (or jsdom) reports 0.
  const width = Math.round(img.width);
  const height = Math.round(img.height);
  return width > 0 && height > 0 ? { width, height } : {};
}

/** The part of `range` inside `article`, or null when they do not overlap. */
function clamp(range: Range, article: Element): Range | null {
  const doc = article.ownerDocument;
  const bounds = doc.createRange();
  bounds.selectNodeContents(article);
  if (range.compareBoundaryPoints(Range.END_TO_START, bounds) >= 0 || range.compareBoundaryPoints(Range.START_TO_END, bounds) <= 0) {
    // range starts at or after the article's end, or ends at or before its start
    return null;
  }

  const clamped = range.cloneRange();
  if (clamped.compareBoundaryPoints(Range.START_TO_START, bounds) < 0) clamped.setStart(bounds.startContainer, bounds.startOffset);
  if (clamped.compareBoundaryPoints(Range.END_TO_END, bounds) > 0) clamped.setEnd(bounds.endContainer, bounds.endOffset);
  return clamped.collapsed ? null : clamped;
}

/** The live elements of `selector` under `article` that `range` reaches, plus the range's own ancestors that match. */
function touched<T extends Element>(range: Range, article: Element, selector: string): T[] {
  const result: T[] = [];
  for (const el of article.querySelectorAll<T>(selector)) {
    if (range.intersectsNode(el)) result.push(el);
  }

  return result;
}

/**
 * Copies what `selection` selects inside `article` (the preview's `.folio-markdown`). Returns null when nothing inside the
 * article is selected (no range, collapsed, or only outside it: the editor, the outline, app UI).
 */
export function extractSelection(selection: Selection | null, article: Element): ExtractedSelection | null {
  if (selection === null || selection.rangeCount === 0 || selection.isCollapsed) return null;
  const inert = article.ownerDocument.implementation.createHTMLDocument('');
  const root = inert.createElement('div');
  const imageSizes: ImageSize[] = [];
  const blocks: BlockSource[] = [];
  const blockElements: Element[] = [];
  for (let i = 0; i < selection.rangeCount; i++) {
    const range = clamp(selection.getRangeAt(i), article);
    if (range === null) continue;

    // Measured on the live nodes, in document order. An image is copied only when the range contains it entirely (it has
    // no inside to start in), which is when intersectsNode is true for a void element.
    for (const img of touched<HTMLImageElement>(range, article, 'img')) imageSizes.push(measure(img));
    let ancestor: Node | null = range.commonAncestorContainer;
    if (ancestor.nodeType !== Node.ELEMENT_NODE) ancestor = ancestor.parentNode;
    const enclosingBlocks: Element[] = [];
    for (let n = ancestor; n !== null && n !== article; n = n.parentNode) {
      if (n instanceof Element && n.matches(SOURCE_BLOCK_SELECTOR)) enclosingBlocks.push(n);
    }

    // A block enclosing the range is an ancestor wrapper in the copy; it comes first in document order.
    for (const el of enclosingBlocks.reverse()) {
      blocks.push(blockSource(el));
      blockElements.push(el);
    }

    for (const el of touched(range, article, SOURCE_BLOCK_SELECTOR)) {
      if (enclosingBlocks.includes(el)) continue;
      blocks.push(blockSource(el));
      blockElements.push(el);
    }

    let copy: Node = inert.importNode(range.cloneContents(), true);
    for (let n = ancestor; n !== null && n !== article && n instanceof Element; n = n.parentNode) {
      const wrapper = inert.importNode(n, false);
      wrapper.appendChild(copy);
      copy = wrapper;
    }

    root.appendChild(copy);
  }

  if (root.childNodes.length === 0) return null;
  return { root, imageSizes, blocks, blockElements };
}
