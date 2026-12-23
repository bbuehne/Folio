/**
 * Issue ids in the rendered view (folio-7f1.1, ADR 0880): the ids of the issues the host sent (`issues.marks`) get a dotted line, and
 * pointing at one, or going to it with the keyboard, shows the issue's title and state.
 *
 * The article is only read. The lines are ranges painted by the browser (CSS Custom Highlight API), the card and the outline are a
 * layer beside the article, so copy, export, print, find, the patcher and the scroll map know nothing of them. All texts of an issue
 * are untrusted and only ever set as text.
 *
 * Keyboard: one tab stop before the document's own links, a list box whose one option is the id the person is at; the arrow keys, Home
 * and End go from id to id, Escape closes the card.
 */
import type { IssueInfo, IssueInfoState, IssuesMarksPayload } from '../bridge/protocol';
import { SKIPPED_SELECTOR, blockOf } from '../find/previewFind';
import { revealRange } from '../find/revealRange';
import type { PatchSlicing } from './patch';

/** Highlight registry name; issueMarks.css styles it with `::highlight(...)`. */
export const ISSUE_HIGHLIGHT = 'folio-issue';
/** The most ids that are marked in one document. */
export const MAX_ISSUE_MARKS = 2000;
/** From a change of the article to the next look at it. */
export const RESCAN_MS = 250;
export const SHOW_MS = 300;
export const HIDE_MS = 250;

const STATES: Readonly<Record<IssueInfoState, string>> = {
  open: 'Open',
  inProgress: 'In progress',
  blocked: 'Blocked',
  deferred: 'Deferred',
  closed: 'Closed',
  other: '',
};

/** Words of ASCII letters, digits, `_` and `-`, joined by single dots. The host has the same rule (Folio.Core, IssueList.TokenEnd). */
const TOKEN = /[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*/gu;
const MAY_GO_ON = /^[A-Za-z0-9_.-]$/u;
const SKIPPED = `${SKIPPED_SELECTOR},.katex`;

export interface IssueMark {
  readonly issue: IssueInfo;
  readonly range: Range;
}

/**
 * The places of `issues` in the text of `content`, in document order. An id may run over several text nodes (coloured code), never over
 * the edge of a block. Gives the turn back whenever `slicing.budgetMs` is used up.
 */
export async function findIssueMarks(content: Element, issues: ReadonlyMap<string, IssueInfo>, slicing: PatchSlicing, stop: () => boolean = () => false): Promise<IssueMark[]> {
  const marks: IssueMark[] = [];
  const doc = content.ownerDocument;
  let nodes: Text[] = [];
  let text = '';
  let block: Element | undefined;
  const flush = (): void => {
    if (text.includes('-')) {
      for (const match of text.matchAll(TOKEN)) {
        const issue = issues.get(match[0]);
        if (issue === undefined) continue;
        const range = doc.createRange();
        setEdge(nodes, match.index, false, (node, offset) => {
          range.setStart(node, offset);
        });
        setEdge(nodes, match.index + match[0].length, true, (node, offset) => {
          range.setEnd(node, offset);
        });
        marks.push({ issue, range });
        if (marks.length >= MAX_ISSUE_MARKS) break;
      }
    }

    nodes = [];
    text = '';
  };

  const walker = doc.createTreeWalker(content, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
    acceptNode(node) {
      if (node.nodeType === Node.TEXT_NODE) return NodeFilter.FILTER_ACCEPT;
      const element = node as Element;
      if (element.matches(SKIPPED)) return NodeFilter.FILTER_REJECT;
      return element.tagName === 'BR' || element.tagName === 'IMG' ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
    },
  });
  let started = slicing.now();
  let seen = 0;
  for (let node = walker.nextNode(); node !== null && marks.length < MAX_ISSUE_MARKS; node = walker.nextNode()) {
    if (node.nodeType !== Node.TEXT_NODE) {
      flush();
      continue;
    }

    const at = blockOf(node, content);
    if (at !== block) flush();
    block = at;
    if (++seen >= 64 && nodes.length === 0 && slicing.now() - started >= slicing.budgetMs) {
      await slicing.yieldToHost();
      if (stop()) return marks;
      started = slicing.now();
      seen = 0;
    }
    nodes.push(node as Text);
    text += (node as Text).data;
    if (!MAY_GO_ON.test(text.slice(-1))) flush();
  }

  if (marks.length < MAX_ISSUE_MARKS) flush();
  return marks;
}

/** The text node and offset of `offset` in the joined text; at an edge between two nodes the end belongs to the first, a start to the second. */
function setEdge(nodes: readonly Text[], offset: number, end: boolean, set: (node: Text, offset: number) => void): void {
  let left = offset;
  for (const node of nodes) {
    if (left < node.length || (end && left === node.length)) {
      set(node, left);
      return;
    }

    left -= node.length;
  }
}

/** Folio's word for the state, or the source's own for one Folio does not know. */
function stateOf(state: IssueInfoState, text: string | undefined): string {
  return state === 'other' ? (text ?? '') : STATES[state];
}

/** "folio-7f1, In progress: Issue ids", for a screen reader. */
export function describeIssue({ id, title, state, stateText }: IssueInfo): string {
  const said = stateOf(state, stateText);
  const head = said === '' ? id : `${id}, ${said}`;
  return title === '' ? head : `${head}: ${title}`;
}

export interface IssueLayerOptions {
  /** The preview pane: the scroll container. */
  readonly root: HTMLElement;
  /** The article with the rendered document. */
  readonly content: HTMLElement;
  readonly slicing: PatchSlicing;
}

export class IssueLayer {
  readonly #root: HTMLElement;
  readonly #content: HTMLElement;
  readonly #slicing: PatchSlicing;
  #issues: ReadonlyMap<string, IssueInfo> = new Map();
  #source = '';
  #marks: readonly IssueMark[] = [];
  /** Bumped when the issues change: a search that is running then is dropped. */
  #epoch = 0;
  #searching = false;
  #again = false;
  #timer: ReturnType<typeof setTimeout> | undefined;
  #observer: MutationObserver | undefined;
  #list: HTMLElement | undefined;
  #layer: HTMLElement | undefined;
  #ring: HTMLElement | undefined;
  #card: HTMLElement | undefined;
  /** The mark the card explains. */
  #shown: IssueMark | undefined;
  /** The mark the keyboard is at, while the list box has the focus. */
  #current: IssueMark | undefined;
  #hoverTimer: ReturnType<typeof setTimeout> | undefined;
  #hovered: IssueMark | undefined;
  #optionId = 0;
  readonly #events = new AbortController();

  constructor(options: IssueLayerOptions) {
    this.#root = options.root;
    this.#content = options.content;
    this.#slicing = options.slicing;
    const signal = this.#events.signal;
    this.#content.addEventListener('pointermove', (e) => { this.#onPointer(e); }, { passive: true, signal });
    this.#content.addEventListener('pointerleave', () => { this.#hover(undefined); }, { signal });
    // A box inside the document (a wide code block) scrolls under the layer; the pane itself carries the layer along.
    this.#root.addEventListener('scroll', (e) => { if (e.target !== this.#root) this.layout(); }, { passive: true, capture: true, signal });
    this.#root.ownerDocument.addEventListener('keydown', (e) => { if (e.key === 'Escape') this.#hideCard(); }, { capture: true, signal });
  }

  /** The marks in the article now, for tests. */
  get marks(): readonly IssueMark[] {
    return this.#marks;
  }

  /** Replaces the issues; no issues remove every mark at once. */
  set(payload: IssuesMarksPayload | undefined): void {
    this.#epoch++;
    this.#issues = new Map((payload?.issues ?? []).map((issue) => [issue.id, issue]));
    this.#source = payload?.source ?? '';
    clearTimeout(this.#timer);
    this.#timer = undefined;
    if (this.#issues.size === 0) {
      this.#observer?.disconnect();
      this.#observer = undefined;
      this.#publish([]);
      return;
    }

    if (this.#observer === undefined) {
      this.#observer = new MutationObserver((records) => {
        // Drawings change by themselves and hold no marks.
        if (records.some((r) => !(r.target instanceof SVGElement))) this.#schedule();
      });
      this.#observer.observe(this.#content, { childList: true, characterData: true, subtree: true });
    }

    void this.#search();
  }

  /** The pane, the zoom or the content changed its size: the card and the outline go to where their id is now. */
  layout(): void {
    if (this.#current !== undefined) this.#placeRing(this.#current);
    if (this.#shown !== undefined) this.#placeCard(this.#shown);
  }

  dispose(): void {
    this.set(undefined);
    clearTimeout(this.#hoverTimer);
    this.#events.abort();
    this.#list?.remove();
    this.#layer?.remove();
  }

  #schedule(): void {
    if (this.#searching) this.#again = true;
    else this.#timer ??= setTimeout(() => {
      this.#timer = undefined;
      void this.#search();
    }, RESCAN_MS);
  }

  async #search(): Promise<void> {
    if (this.#searching) {
      this.#again = true;
      return;
    }

    this.#searching = true;
    const epoch = this.#epoch;
    try {
      const marks = await findIssueMarks(this.#content, this.#issues, this.#slicing, () => this.#epoch !== epoch);
      if (this.#epoch === epoch) this.#publish(marks);
    } finally {
      this.#searching = false;
    }

    // The article changed under the search, or the issues did.
    const again = this.#again || this.#epoch !== epoch;
    this.#again = false;
    if (again && this.#issues.size > 0) this.#schedule();
  }

  #publish(marks: readonly IssueMark[]): void {
    const before = this.#current;
    const beforeAt = before === undefined ? -1 : this.#marks.indexOf(before);
    const shown = this.#shown;
    this.#marks = marks;
    this.#paint();
    this.#hovered = undefined;
    clearTimeout(this.#hoverTimer);
    if (marks.length === 0) {
      const focused = this.#list !== undefined && this.#list === this.#root.ownerDocument.activeElement;
      this.#leave();
      this.#hideCard();
      if (this.#list !== undefined) this.#list.hidden = true;
      if (focused) this.#root.focus({ preventScroll: true });
      return;
    }

    (this.#list ??= this.#createList()).hidden = false;
    if (before !== undefined) {
      // The same id near where it was, without scrolling: an agent that rewrites the file does not move the person.
      const next = marks.reduce<number>((best, m, i) => (m.issue.id === before.issue.id && (best === -1 || Math.abs(i - beforeAt) < Math.abs(best - beforeAt)) ? i : best), -1);
      this.#goTo(marks[next === -1 ? Math.min(Math.max(beforeAt, 0), marks.length - 1) : next], false, shown !== undefined);
    } else if (shown !== undefined) {
      const same = marks.find((m) => sameRange(m.range, shown.range));
      if (same === undefined) this.#hideCard();
      else this.#showCard(same);
    }
  }

  #paint(): void {
    const win = this.#root.ownerDocument.defaultView;
    if (win === null || typeof win.Highlight !== 'function' || !('highlights' in win.CSS)) return;
    if (this.#marks.length === 0) {
      win.CSS.highlights.delete(ISSUE_HIGHLIGHT);
      return;
    }

    const highlight = new win.Highlight(...this.#marks.map((m) => m.range));
    highlight.priority = -1; // below the matches of the find bar
    win.CSS.highlights.set(ISSUE_HIGHLIGHT, highlight);
  }

  // ---- The pointer ----

  #onPointer(e: PointerEvent): void {
    if (this.#marks.length === 0 || e.buttons !== 0) return;
    this.#hover(this.#markAt(e.clientX, e.clientY));
  }

  #markAt(x: number, y: number): IssueMark | undefined {
    const doc = this.#root.ownerDocument;
    let node: Node | undefined;
    let offset = 0;
    if (typeof doc.caretPositionFromPoint === 'function') {
      const caret = doc.caretPositionFromPoint(x, y);
      node = caret?.offsetNode;
      offset = caret?.offset ?? 0;
    }

    if (node?.nodeType !== Node.TEXT_NODE) return undefined;
    // The caret is the nearest one, however far the pointer is from the text: the id must be under the pointer.
    return this.#marks.find((m) => m.range.isPointInRange(node, offset) && [...m.range.getClientRects()].some((r) => x >= r.left && x <= r.right && y >= r.top && y <= r.bottom));
  }

  #hover(mark: IssueMark | undefined): void {
    if (mark === this.#hovered) return;
    this.#hovered = mark;
    clearTimeout(this.#hoverTimer);
    if (mark === undefined && this.#shown === undefined) return;
    this.#hoverTimer = setTimeout(() => {
      if (mark !== undefined) this.#showCard(mark);
      else if (this.#current !== undefined) this.#showCard(this.#current);
      else this.#hideCard();
    }, mark === undefined ? HIDE_MS : SHOW_MS);
  }

  // ---- The keyboard ----

  #createList(): HTMLElement {
    const list = this.#root.ownerDocument.createElement('div');
    list.className = 'folio-issue-list';
    list.tabIndex = 0;
    list.setAttribute('role', 'listbox');
    list.setAttribute('aria-label', 'Issues in this document');
    list.addEventListener('focus', () => {
      const top = this.#root.getBoundingClientRect().top;
      const stops = this.#stops();
      this.#goTo(stops.find((m) => m.range.getBoundingClientRect().top >= top) ?? stops.at(-1), true, true);
    });
    list.addEventListener('blur', () => {
      this.#leave();
      this.#hideCard();
    });
    list.addEventListener('keydown', (e) => {
      this.#onKey(e);
    });
    list.append(this.#option(undefined, 0, 0)); // a list box has at least one option
    this.#content.before(list);
    return list;
  }

  #onKey(e: KeyboardEvent): void {
    if (e.ctrlKey || e.altKey || e.metaKey || e.shiftKey || e.isComposing) return;
    const stops = this.#stops();
    const at = this.#current === undefined ? -1 : stops.indexOf(this.#current);
    const last = stops.length - 1;
    const to = { ArrowDown: at + 1, ArrowRight: at + 1, ArrowUp: at - 1, ArrowLeft: at - 1, Home: 0, End: last }[e.key];
    if (to === undefined) return;
    e.preventDefault(); // the pane would scroll
    this.#goTo(stops[Math.min(last, Math.max(0, to))], true, true);
  }

  /** The marks a person can see: not those in a closed `<details>`. */
  #stops(): readonly IssueMark[] {
    return this.#marks.filter((m) => m.range.startContainer.parentElement?.checkVisibility() === true);
  }

  #goTo(mark: IssueMark | undefined, reveal: boolean, card: boolean): void {
    if (mark === undefined || this.#list === undefined) return;
    this.#current = mark;
    const stops = this.#stops();
    const option = this.#option(mark.issue, stops.indexOf(mark) + 1, stops.length);
    this.#list.replaceChildren(option);
    this.#list.setAttribute('aria-activedescendant', option.id);
    if (reveal) revealRange(this.#root, mark.range);
    this.#placeRing(mark);
    if (card) this.#showCard(mark);
  }

  #leave(): void {
    this.#current = undefined;
    if (this.#ring !== undefined) this.#ring.hidden = true;
  }

  /** A new element for every id: a screen reader reads the option again only when the active one is another. */
  #option(issue: IssueInfo | undefined, at: number, of: number): HTMLElement {
    const option = this.#root.ownerDocument.createElement('div');
    option.id = `folio-issue-option-${String(++this.#optionId)}`;
    option.setAttribute('role', 'option');
    option.setAttribute('aria-selected', issue === undefined ? 'false' : 'true');
    option.setAttribute('aria-label', issue === undefined ? 'Issue ids' : describeIssue(issue));
    if (at > 0) {
      option.setAttribute('aria-posinset', String(at));
      option.setAttribute('aria-setsize', String(of));
    }

    return option;
  }

  // ---- The card and the outline ----

  #ensureLayer(): { layer: HTMLElement; ring: HTMLElement; card: HTMLElement } {
    if (this.#layer === undefined || this.#ring === undefined || this.#card === undefined) {
      const doc = this.#root.ownerDocument;
      const layer = doc.createElement('div');
      layer.className = 'folio-issue-marks';
      const ring = doc.createElement('div');
      ring.className = 'folio-issue-ring';
      ring.hidden = true;
      const card = doc.createElement('div');
      card.className = 'folio-issue-card';
      card.setAttribute('role', 'tooltip');
      card.hidden = true;
      card.addEventListener('pointerenter', () => { clearTimeout(this.#hoverTimer); });
      card.addEventListener('pointerleave', () => {
        this.#hovered = undefined;
        clearTimeout(this.#hoverTimer);
        this.#hoverTimer = setTimeout(() => { if (this.#current === undefined) this.#hideCard(); }, HIDE_MS);
      });
      layer.append(ring, card);
      this.#content.before(layer);
      this.#layer = layer;
      this.#ring = ring;
      this.#card = card;
    }

    return { layer: this.#layer, ring: this.#ring, card: this.#card };
  }

  #showCard(mark: IssueMark): void {
    const { card } = this.#ensureLayer();
    const doc = this.#root.ownerDocument;
    const { id, title, state, stateText } = mark.issue;
    const said = stateOf(state, stateText);
    const body = doc.createElement('div');
    body.className = 'folio-issue-card-body';
    const line = (name: string, text: string): HTMLElement => {
      const el = doc.createElement('div');
      el.className = `folio-issue-${name}`;
      el.dir = 'auto';
      el.textContent = text;
      return el;
    };
    body.append(line('id', said === '' ? id : `${id} · ${said}`));
    if (title !== '') body.append(line('title', title));
    if (this.#source !== '') body.append(line('source', this.#source));
    card.replaceChildren(body);
    card.hidden = false;
    this.#shown = mark;
    this.#placeCard(mark);
  }

  #hideCard(): void {
    clearTimeout(this.#hoverTimer);
    this.#shown = undefined;
    if (this.#card === undefined) return;
    this.#card.hidden = true;
    this.#card.replaceChildren();
  }

  #placeRing(mark: IssueMark): void {
    const { layer, ring } = this.#ensureLayer();
    const box = mark.range.getBoundingClientRect();
    const origin = layer.getBoundingClientRect();
    ring.hidden = box.width === 0;
    ring.style.left = `${String(box.left - origin.left - 2)}px`;
    ring.style.top = `${String(box.top - origin.top - 1)}px`;
    ring.style.width = `${String(box.width + 4)}px`;
    ring.style.height = `${String(box.height + 2)}px`;
  }

  /** Under the id, or above it where the pane ends; never wider than the pane. */
  #placeCard(mark: IssueMark): void {
    const { layer, card } = this.#ensureLayer();
    const at = mark.range.getBoundingClientRect();
    const pane = this.#root.getBoundingClientRect();
    if (at.width === 0 || at.bottom < pane.top || at.top > pane.bottom) {
      this.#hideCard();
      return;
    }

    const origin = layer.getBoundingClientRect();
    const left = pane.left + this.#root.clientLeft;
    const right = left + this.#root.clientWidth;
    card.style.maxWidth = `${String(Math.max(0, this.#root.clientWidth - 16))}px`;
    const size = card.getBoundingClientRect();
    const below = at.bottom + 4;
    const fits = below + size.height <= pane.top + this.#root.clientTop + this.#root.clientHeight - 4;
    const top = fits || at.top - 4 - size.height < pane.top ? below : at.top - 4 - size.height;
    card.style.left = `${String(Math.max(left + 8, Math.min(at.left, right - size.width - 8)) - origin.left)}px`;
    card.style.top = `${String(top - origin.top)}px`;
  }
}

function sameRange(a: Range, b: Range): boolean {
  return a.startContainer === b.startContainer && a.startOffset === b.startOffset;
}
