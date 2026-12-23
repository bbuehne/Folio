/**
 * Which source lines a selection in the rendered Markdown touches (ADR 0869), from the `data-source-*` lines of its blocks.
 * Reads the DOM only.
 */
import { SKIPPED_SELECTOR } from '../find/previewFind';

const POSITIONED = '[data-source-start]';
/** Selected things that hold no text. A diagram or a chart is an `svg`; nothing below it is looked at. */
const ATOMIC = 'img, svg, hr, input, canvas';

export interface SourceLines {
  readonly first: number;
  readonly last: number;
}

export function linesOf(el: Element): SourceLines | undefined {
  const first = Number(el.getAttribute('data-source-start') ?? Number.NaN);
  const last = Number(el.getAttribute('data-source-end') ?? first);
  return Number.isSafeInteger(first) && Number.isSafeInteger(last) && first >= 1 && last >= first ? { first, last } : undefined;
}

/**
 * The lines of the blocks `range` touches inside `content`; undefined when it touches nothing with a place in the source. Only
 * what is really selected counts: a triple click ends at the start of the next block without selecting any of it. An item with a
 * nested list counts with its own lines when only its own text is selected.
 */
export function sourceLinesOf(content: Element, range: Range): SourceLines | undefined {
  const first = edgeLines(content, range, 'first');
  const last = edgeLines(content, range, 'last');
  if (first === undefined || last === undefined) return undefined;
  // A footnote's text is shown at the end but may stand anywhere in the source.
  return { first: Math.min(first.first, last.first), last: Math.max(first.last, last.last) };
}

/** The own lines of the block that holds the first or last selected thing. */
function edgeLines(content: Element, range: Range, edge: 'first' | 'last'): SourceLines | undefined {
  const walker = content.ownerDocument.createTreeWalker(content, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
    acceptNode(node) {
      if (!range.intersectsNode(node)) return NodeFilter.FILTER_REJECT;
      if (node.nodeType === Node.TEXT_NODE) return NodeFilter.FILTER_ACCEPT;
      const el = node as Element;
      if (el.matches(ATOMIC)) return NodeFilter.FILTER_ACCEPT;
      return el.matches(SKIPPED_SELECTOR) ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_SKIP;
    },
  });
  const step = edge === 'first' ? (): Node | null => walker.nextNode() : (): Node | null => (walker.currentNode === content ? walker.lastChild() : walker.previousNode());
  for (let node = step(); node !== null && node !== content; node = step()) {
    if (node.nodeType === Node.TEXT_NODE && !selectsText(range, node as Text)) continue;
    const block = (node.nodeType === Node.TEXT_NODE ? node.parentElement : (node as Element))?.closest(POSITIONED);
    if (block === null || block === undefined || !content.contains(block)) continue;
    const own = ownLines(block, node);
    if (own !== undefined) return own;
  }

  return undefined;
}

/** True when `range` covers something other than white space of `text` (the line breaks between blocks are text nodes too). */
function selectsText(range: Range, text: Text): boolean {
  const from = range.startContainer === text ? range.startOffset : 0;
  const to = range.endContainer === text ? range.endOffset : text.data.length;
  return text.data.slice(from, to).trim() !== '';
}

/** The lines of `block` around `node`, without those of the blocks nested in it before and after `node`. */
function ownLines(block: Element, node: Node): SourceLines | undefined {
  const lines = linesOf(block);
  if (lines === undefined) return undefined;
  let { first, last } = lines;
  for (const nested of block.querySelectorAll(POSITIONED)) {
    const inner = linesOf(nested);
    if (inner === undefined || inner.first < lines.first || inner.last > lines.last) continue;
    const where = node.compareDocumentPosition(nested);
    if ((where & Node.DOCUMENT_POSITION_PRECEDING) !== 0) first = Math.max(first, inner.last + 1);
    else if ((where & Node.DOCUMENT_POSITION_FOLLOWING) !== 0) {
      last = Math.min(last, inner.first - 1);
      break;
    }
  }

  return first <= last ? { first, last } : lines;
}
