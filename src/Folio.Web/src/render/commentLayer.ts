/**
 * The comment marks beside the rendered Markdown (folio-d64.6.2, ADR 0869): one button in the left margin for each block that has
 * comments, and a dotted line down to the last block when a passage covers several.
 *
 * They are a layer of their own over the preview pane, before the article and never inside it. So the document's DOM, which
 * the patcher, the scroll map, the outline, find, copy, export and print work on, knows nothing of them, and nothing moves when
 * a mark comes or goes. The layer has no text nodes: the count is a CSS `attr()`, the name an `aria-label`.
 *
 * Keyboard: the layer is a toolbar with one tab stop, before the document's own links; the arrow keys, Home and End go from mark
 * to mark, Enter or Space activates.
 */
import type { CommentMark } from '../bridge/protocol';
import { describeMarks, isEmptyRange, lastLineOf } from '../editor/commentMarks';
import { linesOf } from './previewPassage';

/** Height and width of a mark at 100 % content zoom (CSS pixels). It fits the article's margin of 32 with the change bar beside it. */
const SIZE = 24;
/** From the left edge of the document's text to that of the mark. */
const LEFT = 30;
const MIN_SIZE = 16;
const NAME_LENGTH = 60;

/** The comments that hang on one block. */
interface Placed {
  readonly marks: CommentMark[];
  /** The block that holds the start of the passage: its mark stands beside it. */
  readonly anchor: Element;
  /** The last block a passage of `marks` reaches (`anchor` itself for a passage inside one block). */
  last: Element;
}

interface Box {
  readonly top: number;
  readonly bottom: number;
}

export interface CommentLayerOptions {
  /** The preview pane: the scroll container. */
  readonly root: HTMLElement;
  /** The article with the rendered document. */
  readonly content: HTMLElement;
  /** A mark was clicked, or Enter or Space pressed on it. */
  readonly activate: (ids: string[]) => void;
}

export class CommentLayer {
  readonly #root: HTMLElement;
  readonly #content: HTMLElement;
  readonly #activate: (ids: string[]) => void;
  #layer: HTMLElement | undefined;
  #placed: Placed[] = [];
  #buttons: HTMLButtonElement[] = [];
  /** The comments of each button, in the order of `#buttons`. */
  #ids: string[][] = [];
  /** The button Tab goes to. */
  #current = 0;

  constructor(options: CommentLayerOptions) {
    this.#root = options.root;
    this.#content = options.content;
    this.#activate = options.activate;
  }

  /** Draws `marks` on the blocks the article shows now; their ranges are those of the text it was rendered from. */
  show(marks: readonly CommentMark[]): void {
    this.#placed = marks.length === 0 ? [] : place(this.#content, marks);
    this.layout();
  }

  clear(): void {
    this.#placed = [];
    this.layout();
  }

  /** Puts the marks beside their blocks again (the pane, the zoom or the content changed its size). Reads the layout once. */
  layout(): void {
    if (this.#placed.length === 0) {
      if (this.#layer !== undefined && this.#buttons.length > 0) this.#draw([], [], 0, SIZE);
      return;
    }

    const root = this.#root.getBoundingClientRect();
    const top = root.top + this.#root.clientTop - this.#root.scrollTop;
    const zoom = this.#zoom();
    const size = Math.max(MIN_SIZE, SIZE * zoom);
    const groups: (Placed & Box)[] = [];
    const rails: Box[] = [];
    const placed = this.#placed
      .map((p) => {
        const box = shownBox(p.anchor);
        const end = p.last === p.anchor ? box : shownBox(p.last);
        return { ...p, top: box.top - top + firstLineCentre(p.anchor, box, zoom) - size / 2, bottom: end.bottom - top, drawn: box.bottom > box.top };
      })
      .sort((a, b) => a.top - b.top);
    for (const p of placed) {
      const before = groups.at(-1);
      // Blocks closer than a mark is high (a dense list, a closed <details>) share one, so marks never cover each other.
      if (before !== undefined && p.drawn && p.top < before.top + size - 0.5) before.marks.push(...p.marks);
      else groups.push({ marks: [...p.marks], anchor: p.anchor, last: p.last, top: p.top, bottom: p.bottom });
      if (p.last !== p.anchor && p.drawn) {
        const rail = rails.at(-1);
        if (rail !== undefined && p.top <= rail.bottom) rails[rails.length - 1] = { top: rail.top, bottom: Math.max(rail.bottom, p.bottom) };
        else rails.push({ top: p.top + size, bottom: p.bottom });
      }
    }

    const article = this.#content.getBoundingClientRect();
    const padding = Number.parseFloat(getComputedStyle(this.#content).paddingLeft) || 0;
    const text = article.left - root.left - this.#root.clientLeft + this.#root.scrollLeft + padding * zoom;
    this.#draw(groups, rails, Math.max(0, text - LEFT * zoom), size);
  }

  #zoom(): number {
    const zoom = Number.parseFloat(getComputedStyle(this.#root).getPropertyValue('--folio-content-zoom'));
    return Number.isFinite(zoom) && zoom > 0 ? zoom : 1;
  }

  #draw(groups: readonly (Placed & Box)[], rails: readonly Box[], left: number, size: number): void {
    const layer = (this.#layer ??= this.#createLayer());
    const doc = this.#root.ownerDocument;
    const focused = this.#buttons.findIndex((b) => b === doc.activeElement);
    const focusedIds = focused === -1 ? undefined : this.#ids[focused];
    const currentIds = this.#ids[this.#current];

    // A button stays with its comments, so a new set or a moved block takes neither the focus nor a tooltip away.
    const free = new Map<string, HTMLButtonElement>();
    this.#buttons.forEach((b, i) => {
      for (const id of this.#ids[i] ?? []) if (!free.has(id)) free.set(id, b);
    });
    const used = new Set<HTMLButtonElement>();
    const buttons = groups.map((g) => {
      const kept = g.marks.map((m) => free.get(m.id)).find((b) => b !== undefined && !used.has(b));
      const button = kept ?? this.#createButton();
      used.add(button);
      return button;
    });
    for (const old of this.#buttons) if (!used.has(old)) old.remove();

    layer.style.setProperty('--folio-comment-size', `${String(size)}px`);
    groups.forEach((g, i) => {
      const button = buttons[i];
      if (button === undefined) return;
      describe(button, g);
      button.style.left = `${String(left)}px`;
      button.style.top = `${String(Math.max(0, g.top))}px`;
      // Only a button that is out of place is moved: moving one takes its focus.
      const at = layer.children[i];
      if (at !== button) layer.insertBefore(button, at ?? null);
    });
    for (const el of [...layer.querySelectorAll('.folio-comment-rail')]) el.remove();
    for (const rail of rails) {
      if (rail.bottom - rail.top < 4) continue;
      const el = doc.createElement('div');
      el.className = 'folio-comment-rail';
      el.setAttribute('aria-hidden', 'true');
      el.style.left = `${String(left + size / 2 - 1)}px`;
      el.style.top = `${String(rail.top)}px`;
      el.style.height = `${String(rail.bottom - rail.top)}px`;
      layer.append(el);
    }

    this.#buttons = buttons;
    this.#ids = groups.map((g) => g.marks.map((m) => m.id));
    layer.hidden = buttons.length === 0;
    const next = this.#ids.findIndex((ids) => ids.some((id) => (focusedIds ?? currentIds)?.includes(id) === true));
    this.#setCurrent(next === -1 ? Math.min(this.#current, Math.max(0, buttons.length - 1)) : next);
    if (focused !== -1 && !buttons.includes(doc.activeElement as HTMLButtonElement)) {
      // The focused mark is gone (its comment was resolved): the next one, else the document, never the start of the page.
      (this.#buttons[this.#current] ?? this.#root).focus({ preventScroll: true });
    }
  }

  #setCurrent(index: number): void {
    this.#current = index;
    this.#buttons.forEach((b, i) => {
      b.tabIndex = i === index ? 0 : -1;
    });
  }

  #createLayer(): HTMLElement {
    const layer = this.#root.ownerDocument.createElement('div');
    layer.className = 'folio-comment-marks';
    layer.setAttribute('role', 'toolbar');
    layer.setAttribute('aria-label', 'Comments');
    layer.setAttribute('aria-orientation', 'vertical');
    layer.addEventListener('keydown', (e) => {
      this.#onKey(e);
    });
    layer.addEventListener('focusin', (e) => {
      const index = this.#buttons.findIndex((b) => b === e.target);
      if (index !== -1) this.#setCurrent(index);
    });
    this.#content.before(layer);
    return layer;
  }

  #createButton(): HTMLButtonElement {
    const button = this.#root.ownerDocument.createElement('button');
    button.type = 'button';
    button.className = 'folio-comment-mark';
    // A click must not take the selection in the text away.
    button.addEventListener('mousedown', (e) => {
      e.preventDefault();
      button.focus({ preventScroll: true });
    });
    button.addEventListener('click', (e) => {
      e.stopPropagation();
      const ids = this.#ids[this.#buttons.indexOf(button)];
      if (ids !== undefined) this.#activate(ids);
    });
    return button;
  }

  #onKey(e: KeyboardEvent): void {
    if (e.ctrlKey || e.altKey || e.metaKey || e.shiftKey || e.isComposing) return;
    const last = this.#buttons.length - 1;
    const to = { ArrowDown: this.#current + 1, ArrowRight: this.#current + 1, ArrowUp: this.#current - 1, ArrowLeft: this.#current - 1, Home: 0, End: last }[e.key];
    if (to === undefined) return;
    e.preventDefault(); // the pane would scroll
    this.#buttons[Math.min(last, Math.max(0, to))]?.focus();
  }
}

/** Finds the blocks of each mark. Marks whose text is not shown (front matter, a link definition) get none. */
function place(content: Element, marks: readonly CommentMark[]): Placed[] {
  const blocks: { el: Element; first: number; last: number }[] = [];
  for (const el of content.querySelectorAll('[data-source-start]')) {
    const lines = linesOf(el);
    if (lines !== undefined) blocks.push({ el, ...lines });
  }

  const placed = new Map<Element, Placed>();
  for (const mark of marks) {
    const from = mark.range.startLine;
    const to = lastLineOf(mark.range);
    let anchor = smallestAt(blocks, from);
    // The passage starts on a line that shows nothing: the first block it reaches.
    for (const b of anchor === undefined ? blocks : []) if (b.first > from && b.first <= to && (anchor === undefined || b.first < anchor.first)) anchor = b;
    // A deleted passage stands at the start of what follows it.
    if (anchor === undefined && isEmptyRange(mark.range)) {
      for (const b of blocks) if (b.first > from && (anchor === undefined || b.first < anchor.first)) anchor = b;
      anchor ??= blocks.at(-1);
    }

    if (anchor === undefined) continue;
    let end: typeof anchor | undefined;
    for (let line = to; line > anchor.last && end === undefined; line--) end = smallestAt(blocks, line);
    const el = visible(anchor.el, content);
    const last = end === undefined ? el : visible(end.el, content);
    const there = placed.get(el);
    if (there === undefined) placed.set(el, { marks: [mark], anchor: el, last });
    else {
      there.marks.push(mark);
      if ((there.last.compareDocumentPosition(last) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0) there.last = last;
    }
  }

  return [...placed.values()];
}

/** The innermost block that covers `line`: the one with the fewest lines, the later one of two alike. */
function smallestAt<T extends { first: number; last: number }>(blocks: readonly T[], line: number): T | undefined {
  let best: T | undefined;
  for (const b of blocks) {
    if (b.first <= line && line <= b.last && (best === undefined || b.last - b.first <= best.last - best.first)) best = b;
  }

  return best;
}

/** `el`, or the outermost closed `<details>` around it, whose summary is what the person sees. */
function visible(el: Element, content: Element): Element {
  let shown = el;
  for (let d = el.closest('details'); d !== null && content.contains(d); d = d.parentElement?.closest('details') ?? null) {
    if (!d.open && !(d.querySelector(':scope > summary')?.contains(el) === true)) shown = d;
  }

  return shown;
}

function shownBox(el: Element): Box {
  const { top, bottom } = el.getBoundingClientRect();
  return { top, bottom };
}

/** From the top of the block to the middle of its first line; of a table row or an image, to its middle at most a line further. */
function firstLineCentre(el: Element, box: Box, zoom: number): number {
  const style = getComputedStyle(el);
  const line = Number.parseFloat(style.lineHeight) || 24;
  const padding = Number.parseFloat(style.paddingTop) || 0;
  const height = box.bottom - box.top;
  if (el.tagName === 'TR') return Math.min(height / 2, line * zoom);
  return Math.min((padding + line / 2) * zoom, Math.max(height, 0) / 2 + padding * zoom);
}

function describe(button: HTMLButtonElement, group: Placed): void {
  const { marks } = group;
  const quote = textOf(group.anchor);
  const label = `${describeMarks(marks)}${quote === '' ? '' : `: ${quote}`}`;
  if (button.getAttribute('aria-label') !== label) button.setAttribute('aria-label', label);
  button.title = marks.length === 1 ? 'Show comment' : 'Show comments';
  button.dataset['look'] = marks.some((m) => m.uncertain) ? 'uncertain' : marks.some((m) => m.kind === 'changed') ? 'changed' : 'found';
  if (marks.length > 1) button.dataset['count'] = marks.length > 99 ? '99+' : String(marks.length);
  else delete button.dataset['count'];
}

/** The start of the block's own text, for the name of its mark. */
function textOf(el: Element): string {
  let text = '';
  const walker = el.ownerDocument.createTreeWalker(el, NodeFilter.SHOW_TEXT);
  for (let n = walker.nextNode(); n !== null && text.trim().length <= NAME_LENGTH; n = walker.nextNode()) text += (n as Text).data;
  const flat = text.replace(/\s+/g, ' ').trim();
  const chars = Array.from(flat);
  return chars.length > NAME_LENGTH ? `${chars.slice(0, NAME_LENGTH).join('').trimEnd()}…` : flat;
}
