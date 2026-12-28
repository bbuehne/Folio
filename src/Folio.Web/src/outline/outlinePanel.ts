/**
 * The outline panel (folio-y2u.2, ADR 0530, 0531, SPEC 5.7): the open document's headings, in a column at the right edge of
 * the editor page. A click (or Enter) on an entry calls `navigate`, which moves the editor and the preview.
 *
 * - It follows the session as a {@link DocumentObserver}: the list is rebuilt from the live model text a short while after
 *   the last edit (Markdown parses on the main thread, so edits are coalesced), and at once on open and on a language
 *   change. A result for text that has since changed is dropped. An update of the same document changes the list in place
 *   (ADR 0861): a heading that is still there keeps its element, and with it the focus, the current mark and the scroll
 *   position, also when it moved to another line.
 * - Markdown, HTML and LaTeX have an outline (`outlineKindFor`); for other documents the panel and its toggle are hidden.
 * - The panel is closed until the user opens it, and the choice is remembered in `localStorage`. While it is closed it takes
 *   no room: a small button floats at the top-right corner of the page, and Alt+Shift+O toggles it. Open, it takes the
 *   right 240 px and has its own close button. The shell's View > Outline command reaches the panel as `view.toggleOutline`
 *   ({@link OutlinePanel.toggleFromHost}, folio-y2u.7, ADR 0534).
 * - Nothing here touches Monaco or the preview: `navigate` is supplied by main.ts. It gets the entry's position in the list,
 *   which for HTML is its position among the document's `h1`-`h6` elements (ADR 0533).
 */
import type { DocumentObserver, ObservedDocument } from '../editor/session';
import { chordOf } from '../editor/keyboard';
import { isMac } from '../platform';
import { extractOutline, outlineKindFor, type OutlineEntry, type OutlineKind, type OutlineResult } from './extract';

/** The panel's own key: with Option+Shift a Mac types a letter (Ø), so there it is Control+Command+O (ADR 0871). */
// On a Mac the key belongs to the shell's command, which the user can change, and the page has none of its own (ADR 0897).
const OUTLINE_CHORD = isMac ? undefined : 'Alt+Shift+KeyO';
const OUTLINE_KEYS = isMac ? '' : ' (Alt+Shift+O)';

export const OUTLINE_STORAGE_KEY = 'folio.outline.open';
export const OUTLINE_DEBOUNCE_MS = 250;

export interface OutlinePanelOptions {
  /** The page's view host (`.folio-views`, a flex row): the panel and the toggle are appended to it. */
  readonly host: HTMLElement;
  /** Called when the user picks an entry; `index` is its 0-based position in {@link OutlinePanel.entries}. */
  readonly navigate: (entry: OutlineEntry, index: number, kind: OutlineKind) => void;
  /** Remembers whether the panel is open; `undefined` keeps it for this page only. */
  readonly storage?: Pick<Storage, 'getItem' | 'setItem'> | undefined;
  readonly debounceMs?: number;
  /** Replaceable in tests. */
  readonly extract?: (text: string, languageId: string) => Promise<OutlineResult>;
}

export class OutlinePanel implements DocumentObserver {
  readonly #host: HTMLElement;
  readonly #navigate: (entry: OutlineEntry, index: number, kind: OutlineKind) => void;
  readonly #storage: Pick<Storage, 'getItem' | 'setItem'> | undefined;
  readonly #debounceMs: number;
  readonly #extract: (text: string, languageId: string) => Promise<OutlineResult>;
  readonly #panel: HTMLElement;
  readonly #close: HTMLButtonElement;
  readonly #toggle: HTMLButtonElement;
  readonly #status: HTMLElement;
  readonly #list: HTMLElement;
  #doc: ObservedDocument | undefined;
  #open: boolean;
  /** The text the list shows is older than the document: build it when the panel is open. */
  #dirty = false;
  #timer: ReturnType<typeof setTimeout> | undefined;
  #ticket = 0;
  #entries: readonly OutlineEntry[] = [];
  #kind: OutlineKind | undefined;
  /** The list shows another document (or language): the next build starts it anew instead of updating it. */
  #fresh = true;
  #disposed = false;

  constructor(options: OutlinePanelOptions) {
    this.#host = options.host;
    this.#navigate = options.navigate;
    this.#storage = options.storage;
    this.#debounceMs = options.debounceMs ?? OUTLINE_DEBOUNCE_MS;
    this.#extract = options.extract ?? extractOutline;
    this.#open = readOpen(this.#storage);

    const doc = this.#host.ownerDocument;
    this.#panel = doc.createElement('aside');
    this.#panel.id = 'folio-outline';
    this.#panel.className = 'folio-outline';
    this.#panel.setAttribute('aria-label', 'Outline');

    const title = doc.createElement('div');
    title.className = 'folio-outline-title';
    const heading = doc.createElement('span');
    heading.textContent = 'Outline';
    this.#close = doc.createElement('button');
    this.#close.type = 'button';
    this.#close.id = 'folio-outline-close';
    this.#close.className = 'folio-outline-close';
    this.#close.textContent = '×';
    this.#close.title = `Hide the outline${OUTLINE_KEYS}`;
    this.#close.setAttribute('aria-label', 'Hide the outline');
    this.#close.addEventListener('click', this.#onToggle);
    title.append(heading, this.#close);
    this.#status = doc.createElement('div');
    this.#status.className = 'folio-outline-status';
    this.#status.setAttribute('role', 'status');
    this.#list = doc.createElement('ul');
    this.#list.className = 'folio-outline-list';
    this.#list.setAttribute('aria-label', 'Headings');
    this.#panel.append(title, this.#status, this.#list);

    // Floats over the page's top-right corner while the panel is closed; no layout space.
    this.#toggle = doc.createElement('button');
    this.#toggle.type = 'button';
    this.#toggle.id = 'folio-outline-toggle';
    this.#toggle.className = 'folio-outline-toggle';
    this.#toggle.setAttribute('aria-controls', this.#panel.id);
    this.#toggle.setAttribute('aria-label', 'Show the outline');
    const glyph = doc.createElement('span');
    glyph.className = 'folio-outline-glyph';
    glyph.setAttribute('aria-hidden', 'true');
    this.#toggle.append(glyph);
    this.#toggle.addEventListener('click', this.#onToggle);

    this.#list.addEventListener('click', this.#onListClick);
    this.#list.addEventListener('keydown', this.#onListKey);
    doc.defaultView?.addEventListener('keydown', this.#onWindowKey);
    this.#host.append(this.#panel, this.#toggle);
    this.#apply();
  }

  /** True while the panel is open (it may still be hidden: no document with an outline). */
  get isOpen(): boolean {
    return this.#open;
  }

  /** The entries the list shows now (tests, diagnostics). */
  get entries(): readonly OutlineEntry[] {
    return this.#entries;
  }

  /** The panel's element (region cycling, ADR 0821: whether focus is inside it). */
  get element(): HTMLElement {
    return this.#panel;
  }

  /** True while the panel is shown: open, for a document with an outline. */
  get shown(): boolean {
    return !this.#panel.hidden;
  }

  /**
   * Gives the shown panel the keyboard (region cycling, ADR 0821): the current heading (`aria-current`), else the first one,
   * else the panel's Hide button (no headings yet). False while the panel is hidden.
   */
  focus(): boolean {
    if (this.#panel.hidden) return false;
    const target =
      this.#list.querySelector<HTMLButtonElement>('button[aria-current]') ?? this.#list.querySelector<HTMLButtonElement>('button') ?? this.#close;
    target.focus();
    return true;
  }

  setOpen(open: boolean): void {
    if (open === this.#open) return;
    this.#open = open;
    try {
      this.#storage?.setItem(OUTLINE_STORAGE_KEY, open ? '1' : '0');
    } catch {
      // Storage full or unavailable: the choice holds for this page.
    }

    this.#apply();
    if (open && this.#dirty) this.#schedule(0);
  }

  /**
   * `view.toggleOutline` (folio-y2u.7, ADR 0534): the shell's View > Outline command. Toggles the panel, or sets it to `open`
   * when given. Returns false (and changes nothing) for another document than the open one or a document without an outline.
   * Keyboard focus is not moved: the shell gives it back to the page as after any menu command.
   */
  toggleFromHost(docId: string, open?: boolean): boolean {
    if (this.#doc?.docId !== docId || this.#kind === undefined) return false;
    this.setOpen(open ?? !this.#open);
    return true;
  }

  // ---- DocumentObserver ---------------------------------------------------------------------------

  opened(doc: ObservedDocument): void {
    const kind = outlineKindFor(doc.languageId);
    if (this.#doc?.docId !== doc.docId || this.#kind !== kind) this.#fresh = true;
    this.#doc = doc;
    this.#kind = kind;
    this.#entries = [];
    this.#dirty = true;
    this.#apply();
    this.#schedule(0);
  }

  changed(doc: ObservedDocument): void {
    if (this.#doc?.docId !== doc.docId) return;
    this.#doc = doc;
    this.#dirty = true;
    this.#ticket++; // a build of the older text, still running, is dropped when it ends
    this.#schedule(this.#debounceMs);
  }

  languageChanged(doc: ObservedDocument): void {
    if (this.#doc?.docId !== doc.docId) return;
    this.#doc = doc;
    this.#kind = outlineKindFor(doc.languageId);
    this.#fresh = true;
    this.#entries = [];
    this.#dirty = true;
    this.#apply();
    this.#schedule(0);
  }

  closed(): void {
    this.#doc = undefined;
    this.#kind = undefined;
    this.#fresh = true;
    this.#entries = [];
    this.#dirty = false;
    this.#ticket++;
    this.#cancelTimer();
    this.#apply();
  }

  dispose(): void {
    this.#disposed = true;
    this.#ticket++;
    this.#cancelTimer();
    this.#toggle.removeEventListener('click', this.#onToggle);
    this.#close.removeEventListener('click', this.#onToggle);
    this.#list.removeEventListener('click', this.#onListClick);
    this.#list.removeEventListener('keydown', this.#onListKey);
    this.#host.ownerDocument.defaultView?.removeEventListener('keydown', this.#onWindowKey);
    this.#panel.remove();
    this.#toggle.remove();
    delete this.#host.dataset['folioOutline'];
  }

  // ---- Building the list --------------------------------------------------------------------------

  #schedule(ms: number): void {
    this.#cancelTimer();
    if (this.#doc === undefined || this.#kind === undefined || !this.#open) return;
    this.#timer = setTimeout(() => {
      this.#timer = undefined;
      void this.#rebuild();
    }, ms);
  }

  #cancelTimer(): void {
    if (this.#timer !== undefined) clearTimeout(this.#timer);
    this.#timer = undefined;
  }

  async #rebuild(): Promise<void> {
    const doc = this.#doc;
    if (doc === undefined || this.#kind === undefined || this.#disposed) return;
    const ticket = ++this.#ticket;
    const version = doc.version;
    this.#dirty = false;
    this.#panel.dataset['folioOutlineState'] = 'building';
    const result = await this.#extract(doc.getText(), doc.languageId);
    // A newer request, a closed document or a newer version owns the list now.
    if (ticket !== this.#ticket) return;
    this.#show(result, version);
  }

  #show(result: OutlineResult, version: number): void {
    if (this.#fresh) this.#list.replaceChildren();
    this.#fresh = false;
    this.#status.textContent = '';
    this.#panel.dataset['folioOutlineState'] = result.status;
    this.#panel.dataset['folioOutlineVersion'] = String(version);

    if (result.status === 'ok') {
      this.#update(result.entries, result.kind === 'latex' ? 'level ' : 'H');
      if (result.entries.length === 0) this.#status.textContent = 'No headings';
      return;
    }

    this.#update([], '');
    if (result.status === 'too-large') this.#status.textContent = 'The outline is not built for very large documents.';
    else if (result.status === 'failed') this.#status.textContent = `The outline could not be built: ${result.message}`;
  }

  /** Makes the list show `entries`, keeping the rows of headings that are still there. `levelName` stands before the level in titles. */
  #update(entries: readonly OutlineEntry[], levelName: string): void {
    const doc = this.#host.ownerDocument;
    const rows = [...this.#list.children] as HTMLLIElement[];
    const kept = matchHeadings(rows.map(headingOf), entries);
    const focused = rows.findIndex((row) => row.contains(doc.activeElement));
    const focusedElement = focused < 0 ? null : (doc.activeElement as HTMLElement);

    const staying = new Set(kept.filter((old) => old !== undefined));
    rows.forEach((row, old) => {
      if (!staying.has(old)) row.remove();
    });
    const now = entries.map((entry, index) => {
      const old = kept[index];
      const row = (old === undefined ? undefined : rows[old]) ?? newRow(doc);
      fillRow(row, entry, index, levelName);
      // Inserting an element that is already in its place would take the focus from it.
      const there = this.#list.children[index];
      if (there !== row) this.#list.insertBefore(row, there ?? null);
      return row;
    });
    this.#entries = entries;

    if (focusedElement === null || doc.activeElement === focusedElement) return;
    // The focused heading was moved or is gone: the row that took its place, else the last one; the panel's button for an empty list.
    let before = focused;
    if (!staying.has(focused)) {
      do before--;
      while (before >= 0 && !staying.has(before));
      const previous = before < 0 ? undefined : rows[before];
      const place = previous === undefined ? 0 : now.indexOf(previous) + 1;
      (now[Math.min(place, now.length - 1)]?.querySelector('button') ?? this.#close).focus({ preventScroll: true });
    } else {
      focusedElement.focus({ preventScroll: true });
    }
  }

  #apply(): void {
    const available = this.#doc !== undefined && this.#kind !== undefined;
    this.#toggle.hidden = !available || this.#open;
    this.#panel.hidden = !available || !this.#open;
    this.#toggle.setAttribute('aria-expanded', String(available && this.#open));
    this.#toggle.title = `Show the outline of headings${OUTLINE_KEYS}`;
    if (available) this.#host.dataset['folioOutline'] = this.#open ? 'open' : 'closed';
    else delete this.#host.dataset['folioOutline'];
    if (!available) {
      this.#list.replaceChildren();
      this.#status.textContent = '';
      delete this.#panel.dataset['folioOutlineState'];
      delete this.#panel.dataset['folioOutlineVersion'];
    }
  }

  // ---- Events -------------------------------------------------------------------------------------

  readonly #onToggle = (): void => {
    this.setOpen(!this.#open);
  };

  /** Alt+Shift+O. On a Mac the shell has the key. The host's forwarded chords are handled first (the keyboard router swallows them), so they win. */
  readonly #onWindowKey = (e: KeyboardEvent): void => {
    if (e.isComposing || OUTLINE_CHORD === undefined || chordOf(e) !== OUTLINE_CHORD) return;
    if (this.#doc === undefined || this.#kind === undefined) return;
    e.preventDefault();
    if (e.repeat) return; // held down: the panel changes once, not back and forth (ADR 0897)
    this.setOpen(!this.#open);
  };

  readonly #onListClick = (e: Event): void => {
    const button = e.target instanceof Element ? e.target.closest<HTMLButtonElement>('button.folio-outline-item') : null;
    if (button === null || this.#kind === undefined) return;
    const index = Number(button.dataset['index']);
    const entry = this.#entries[index];
    if (entry === undefined) return;
    for (const other of this.#list.querySelectorAll('[aria-current]')) other.removeAttribute('aria-current');
    button.setAttribute('aria-current', 'location');
    this.#navigate(entry, index, this.#kind);
  };

  readonly #onListKey = (e: KeyboardEvent): void => {
    if (e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return;
    const items = [...this.#list.querySelectorAll<HTMLButtonElement>('button.folio-outline-item')];
    const at = items.indexOf(this.#host.ownerDocument.activeElement as HTMLButtonElement);
    let next: number;
    if (e.key === 'ArrowDown') next = Math.min(items.length - 1, at + 1);
    else if (e.key === 'ArrowUp') next = Math.max(0, at - 1);
    else if (e.key === 'Home') next = 0;
    else if (e.key === 'End') next = items.length - 1;
    else return;
    items[next]?.focus();
    e.preventDefault();
    e.stopPropagation();
  };
}

function newRow(doc: Document): HTMLLIElement {
  const row = doc.createElement('li');
  row.className = 'folio-outline-row';
  const button = doc.createElement('button');
  button.type = 'button';
  button.className = 'folio-outline-item';
  row.append(button);
  return row;
}

function fillRow(row: HTMLLIElement, entry: OutlineEntry, index: number, levelName: string): void {
  const button = row.querySelector('button');
  if (button === null) return;
  const empty = entry.text === '';
  const label = empty ? '(empty heading)' : entry.text;
  button.dataset['index'] = String(index);
  button.dataset['depth'] = String(entry.depth);
  button.dataset['line'] = String(entry.line);
  button.style.setProperty('--folio-outline-level', String(entry.level));
  if (button.textContent !== label) button.textContent = label;
  button.classList.toggle('folio-outline-empty', empty);
  button.title = `${empty ? 'Empty heading' : entry.text} (${levelName}${String(entry.depth)}, line ${String(entry.line)})`;
}

type Heading = Pick<OutlineEntry, 'depth' | 'text' | 'line'>;

/** What a row shows, read back from it. */
function headingOf(row: Element): Heading {
  const button = row.querySelector('button');
  const empty = button?.classList.contains('folio-outline-empty') === true;
  return { depth: Number(button?.dataset['depth']), text: empty ? '' : (button?.textContent ?? ''), line: Number(button?.dataset['line']) };
}

/**
 * For each heading in `now` the position in `before` of the heading it is, or `undefined` for a new one. Headings are the same
 * when level and text are the same, then when the text is; the line is no part of it. Equal headings ("Example" in every
 * section) are matched as one edit leaves them: those before the edit are on their old line, the rest are counted from the end.
 * The same rule as the host's lists (`ListSync`, ADR 0861).
 */
export function matchHeadings(before: readonly Heading[], now: readonly Heading[]): (number | undefined)[] {
  const kept: (number | undefined)[] = now.map(() => undefined);
  const used = new Set<number>();
  for (const key of [(h: Heading) => `${String(h.depth)} ${h.text}`, (h: Heading) => h.text]) {
    const groups = new Map<string, { readonly old: number[]; readonly next: number[] }>();
    before.forEach((h, i) => {
      if (used.has(i)) return;
      const k = key(h);
      const group = groups.get(k);
      if (group === undefined) groups.set(k, { old: [i], next: [] });
      else group.old.push(i);
    });
    now.forEach((h, i) => {
      if (kept[i] === undefined) groups.get(key(h))?.next.push(i);
    });
    for (const { old, next } of groups.values()) {
      const count = Math.min(old.length, next.length);
      const keep = (o: number | undefined, n: number | undefined): void => {
        if (o === undefined || n === undefined) return;
        kept[n] = o;
        used.add(o);
      };
      let head = 0;
      while (head < count && before[old[head] ?? -1]?.line === now[next[head] ?? -1]?.line) {
        keep(old[head], next[head]);
        head++;
      }

      for (let tail = 1; tail <= count - head; tail++) keep(old.at(-tail), next.at(-tail));
    }
  }

  return kept;
}

function readOpen(storage: Pick<Storage, 'getItem' | 'setItem'> | undefined): boolean {
  try {
    return storage?.getItem(OUTLINE_STORAGE_KEY) === '1';
  } catch {
    return false;
  }
}

/**
 * Fans one session observer slot out to several observers, in the order given. One that throws does not keep the event from the
 * others; the first error is thrown after all of them ran, and the session reports it (ADR 0854).
 */
export function combineObservers(...observers: readonly DocumentObserver[]): DocumentObserver {
  const each = (call: (o: DocumentObserver) => void): void => {
    const errors: unknown[] = [];
    for (const o of observers) {
      try {
        call(o);
      } catch (e) {
        errors.push(e);
      }
    }

    if (errors.length > 0) throw errors[0];
  };
  return {
    opened: (doc) => {
      each((o) => {
        o.opened(doc);
      });
    },
    changed: (doc) => {
      each((o) => {
        o.changed(doc);
      });
    },
    languageChanged: (doc) => {
      each((o) => {
        o.languageChanged(doc);
      });
    },
    readOnlyChanged: (doc) => {
      each((o) => {
        o.readOnlyChanged?.(doc);
      });
    },
    marksChanged: (doc, state) => {
      each((o) => {
        o.marksChanged?.(doc, state);
      });
    },
    commentMarksChanged: (doc, marks) => {
      each((o) => {
        o.commentMarksChanged?.(doc, marks);
      });
    },
    closed: () => {
      each((o) => {
        o.closed();
      });
    },
  };
}
