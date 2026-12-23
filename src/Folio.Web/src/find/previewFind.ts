/**
 * Finding text in the rendered view (folio-6ov, ADR 0824): the preview pane's rendered Markdown, LaTeX or CSV table.
 *
 * The DOM is only read. Matches are shown with the CSS Custom Highlight API (`CSS.highlights`): ranges painted by the browser,
 * so no element is added, wrapped or changed, the preview's patcher, scroll map and copy never see them, and nothing can reach
 * the document model. Closing the bar deletes the highlights; a re-render (the preview patches its DOM) recounts them.
 *
 * What is searched: the text a reader sees. Skipped: script and style, SVG (Mermaid, Vega and map drawings are pictures), the
 * MathML copy KaTeX keeps for screen readers (its visible HTML is searched, letter by letter), content of a closed `<details>`
 * other than its summary, hidden elements, the code block toolbar, CSV row numbers, the preview's own bars, and the find bar.
 */
import { MAX_MATCHES, TextIndex, findMatches, firstAtOrBelow, stepIndex, type FindOptions, type Match, type TextPiece } from './textSearch';

/** Highlight registry names; preview.css styles them with `::highlight(...)`. */
export const MATCH_HIGHLIGHT = 'folio-find-match';
export const CURRENT_HIGHLIGHT = 'folio-find-current';

/** Elements whose text is never searched. */
export const SKIPPED_SELECTOR = [
  'script',
  'style',
  'template',
  'noscript',
  'svg',
  '[hidden]',
  '.katex-mathml',
  '.folio-code-tools',
  '.folio-csv-rownum',
  '.folio-remote-bar',
  '.folio-image',
  '.folio-preview-notice',
  '.folio-comment-marks',
  '.folio-find-dock',
].join(',');

/** Elements that start a new block: a match never crosses their edges. */
const BLOCK_TAGS = new Set([
  'ADDRESS', 'ARTICLE', 'ASIDE', 'BLOCKQUOTE', 'CAPTION', 'DD', 'DETAILS', 'DIV', 'DL', 'DT', 'FIELDSET', 'FIGCAPTION', 'FIGURE',
  'FOOTER', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6', 'HEADER', 'HR', 'LI', 'MAIN', 'NAV', 'OL', 'P', 'PRE', 'SECTION', 'SUMMARY',
  'TABLE', 'TBODY', 'TD', 'TFOOT', 'TH', 'THEAD', 'TR', 'UL',
]);

/** The rendered text of `root` as pieces, with the text node of each. */
export function collectText(root: Element): { pieces: TextPiece[]; nodes: Text[] } {
  const pieces: TextPiece[] = [];
  const nodes: Text[] = [];
  const blocks = new Map<Element, number>();
  let breaks = 0; // a <br> or an image inside a block starts a new one
  const doc = root.ownerDocument;
  const walker = doc.createTreeWalker(root, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
    acceptNode(node) {
      if (node.nodeType === Node.TEXT_NODE) return (node as Text).data.length > 0 ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
      const element = node as Element;
      if (element.matches(SKIPPED_SELECTOR) || isClosedDetailsBody(element)) return NodeFilter.FILTER_REJECT;
      // A line break or an image is returned as a marker; every other element is walked through (FILTER_SKIP visits its children).
      return element.tagName === 'BR' || element.tagName === 'IMG' ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
    },
  });
  for (let node = walker.nextNode(); node !== null; node = walker.nextNode()) {
    if (node.nodeType !== Node.TEXT_NODE) {
      breaks++;
      continue;
    }

    const text = node as Text;
    const blockElement = blockOf(text, root);
    let id = blocks.get(blockElement);
    if (id === undefined) {
      id = blocks.size;
      blocks.set(blockElement, id);
    }

    pieces.push({ text: text.data, block: id * 1_000_000 + breaks });
    nodes.push(text);
  }

  return { pieces, nodes };
}

function isClosedDetailsBody(element: Element): boolean {
  const parent = element.parentElement;
  return parent !== null && parent.tagName === 'DETAILS' && !(parent as HTMLDetailsElement).open && element.tagName !== 'SUMMARY';
}

function blockOf(node: Node, root: Element): Element {
  for (let el = node.parentElement; el !== null; el = el.parentElement) {
    if (el === root || BLOCK_TAGS.has(el.tagName)) return el;
  }

  return root;
}

export interface PreviewFindState {
  readonly count: number;
  /** 0-based index of the current match, or -1. */
  readonly current: number;
  readonly truncated: boolean;
}

/**
 * The matches of one query in the rendered view, their highlights and the current one. Created by the find bar; `search`
 * runs a query, `step` moves, `refresh` recounts after a re-render, `clear` removes every highlight.
 */
export class PreviewFinder {
  readonly #root: HTMLElement;
  readonly #win: Window & typeof globalThis;
  #ranges: Range[] = [];
  #current = -1;
  #truncated = false;

  constructor(root: HTMLElement) {
    this.#root = root;
    const win = root.ownerDocument.defaultView;
    if (win === null) throw new Error('The preview has no window.');
    this.#win = win;
  }

  /** True when the browser can paint highlights without touching the DOM (Chromium 105+; WebView2 always). */
  get highlightsSupported(): boolean {
    return typeof this.#win.Highlight === 'function' && typeof this.#win.CSS === 'object' && 'highlights' in this.#win.CSS;
  }

  get state(): PreviewFindState {
    return { count: this.#ranges.length, current: this.#current, truncated: this.#truncated };
  }

  /**
   * Finds `query` and makes the first match at or below the top of the view current (scrolled into view with `reveal`).
   * An empty query clears everything.
   */
  search(query: string, options: FindOptions, reveal = true): PreviewFindState {
    this.#collect(query, options);
    this.#current = this.#ranges.length === 0 ? -1 : firstAtOrBelow(this.#ranges.map((r) => r.getBoundingClientRect().top), this.#visibleTop());
    this.#paint();
    if (reveal) this.#reveal();
    return this.state;
  }

  /** The next (or previous) match, wrapping at both ends, scrolled into view. */
  step(forward: boolean): PreviewFindState {
    this.#current = stepIndex(this.#current, this.#ranges.length, forward);
    this.#paint();
    this.#reveal();
    return this.state;
  }

  /**
   * Recounts after the view changed (a re-render, a block that finished drawing): the query is kept, the current match stays
   * at the same position in the list (clamped), and the view is not scrolled, so an agent rewriting the file does not move it.
   */
  refresh(query: string, options: FindOptions): PreviewFindState {
    const before = this.#current;
    this.#collect(query, options);
    this.#current = this.#ranges.length === 0 ? -1 : Math.min(Math.max(before, 0), this.#ranges.length - 1);
    this.#paint();
    return this.state;
  }

  /** Removes every highlight and forgets the matches. */
  clear(): void {
    this.#ranges = [];
    this.#current = -1;
    this.#truncated = false;
    this.#paint();
  }

  /** The current match's text (for the bar's live region and tests), or undefined. */
  get currentText(): string | undefined {
    return this.#ranges[this.#current]?.toString();
  }

  #collect(query: string, options: FindOptions): void {
    const { pieces, nodes } = collectText(this.#root);
    const index = new TextIndex(pieces);
    const { matches, truncated } = findMatches(index.text, query, options, MAX_MATCHES);
    this.#truncated = truncated;
    this.#ranges = matches.map((m) => this.#rangeOf(index, nodes, m)).filter((r): r is Range => r !== undefined);
  }

  #rangeOf(index: TextIndex, nodes: readonly Text[], match: Match): Range | undefined {
    const start = index.locate(match.start);
    const end = index.locate(match.end, true);
    const startNode = start === undefined ? undefined : nodes[start.piece];
    const endNode = end === undefined ? undefined : nodes[end.piece];
    if (start === undefined || end === undefined || startNode === undefined || endNode === undefined) return undefined;
    const range = this.#root.ownerDocument.createRange();
    range.setStart(startNode, start.offset);
    range.setEnd(endNode, end.offset);
    return range;
  }

  #paint(): void {
    if (!this.highlightsSupported) {
      this.#select();
      return;
    }

    const registry = this.#win.CSS.highlights;
    if (this.#ranges.length === 0) {
      registry.delete(MATCH_HIGHLIGHT);
      registry.delete(CURRENT_HIGHLIGHT);
      return;
    }

    const all = new this.#win.Highlight(...this.#ranges);
    all.priority = 0;
    registry.set(MATCH_HIGHLIGHT, all);
    const current = this.#ranges[this.#current];
    if (current === undefined) {
      registry.delete(CURRENT_HIGHLIGHT);
    } else {
      const mark = new this.#win.Highlight(current);
      mark.priority = 1;
      registry.set(CURRENT_HIGHLIGHT, mark);
    }
  }

  /** Without the Highlight API (not in any supported engine): the current match is selected instead. */
  #select(): void {
    const selection = this.#win.getSelection();
    const current = this.#ranges[this.#current];
    if (selection === null || current === undefined) return;
    selection.removeAllRanges();
    selection.addRange(current);
  }

  #visibleTop(): number {
    return this.#root.getBoundingClientRect().top + this.#dockHeight();
  }

  #dockHeight(): number {
    const bar = this.#root.querySelector('.folio-find-bar');
    return bar instanceof HTMLElement && !bar.hidden ? bar.getBoundingClientRect().height + 8 : 0;
  }

  /** Scrolls every scrolling box between the current match and the preview so the match is in view, below the find bar. */
  #reveal(): void {
    const range = this.#ranges[this.#current];
    if (range === undefined) return;
    const margin = 32;
    const start = range.startContainer;
    let element: Element | null = start instanceof Element ? start : start.parentElement;
    while (element !== null) {
      if (element instanceof HTMLElement && this.#scrolls(element)) {
        const rect = range.getBoundingClientRect();
        const box = element.getBoundingClientRect();
        const top = box.top + (element === this.#root ? this.#dockHeight() : 0);
        if (rect.top < top + margin || rect.bottom > box.bottom - margin) {
          element.scrollTop += rect.top - (top + box.bottom) / 2 + rect.height / 2;
        }

        if (rect.left < box.left || rect.right > box.right) {
          element.scrollLeft += rect.left - box.left - box.width / 3;
        }
      }

      if (element === this.#root) break;
      element = element.parentElement;
    }
  }

  #scrolls(element: HTMLElement): boolean {
    if (element.scrollHeight <= element.clientHeight && element.scrollWidth <= element.clientWidth) return false;
    const style = this.#win.getComputedStyle(element);
    return /(auto|scroll)/u.test(style.overflowY) || /(auto|scroll)/u.test(style.overflowX);
  }
}
