/**
 * The rows of a `.log` or `.jsonl` document in the preview pane (folio-d64.8, ADR 0874): a filter bar and one row per line, of which only the
 * ones on screen are elements. The pane is the scroll container.
 *
 * Everything from the file is set with `textContent`. The view reads the document and never changes it.
 *
 * Rows are kept by line number, so text added at the end touches nothing that is there: the row that has the focus, the rows a selection
 * starts and ends in and the opened rows stay the same elements, and the scroll position is not set. A row that has the focus or an end of the
 * selection stays an element when it is scrolled out of view.
 *
 * {@link LogView.prepare} does the reading and filtering in slices and changes nothing; {@link LogView.commit} shows its result.
 */
import type { LineRange } from '../editor/changedRegions';
import { stepRun } from '../editor/changeMarks';
import { usedByInputMethod } from '../editor/composing';
import { hasCtrl, hasWin } from '../platform';
import { cut, displayText } from './display';
import { type JsonSummary, prettyJson, summarize } from './jsonLine';
import { LEVEL_LABELS } from './levels';
import { buildIndex, type FilterResult, filterLines, isFiltering, type LevelChoice, type LogFilter, LogIndex, type LogKind, NO_FILTER, runSliced, sameFilter, type Slicing, upperBound } from './logIndex';
import { RowLayout, rowLimit } from './rowLayout';

/** Characters of a line in its row; the rest is in the opened row. */
export const ROW_CHARS = 1000;
/** Characters an opened row shows at first, and more with each "Show more". */
export const OPEN_CHARS = 100_000;
/** The row height in log.css. */
export const ROW_HEIGHT = 22;
/** Rows made above and below the ones in view. */
const OVERSCAN = 10;
/** Where there is no layout (unit tests). */
const FALLBACK_HEIGHT = 600;
const FALLBACK_COLUMNS = 100;
/** A filter that takes longer than this says that it is working. */
const BUSY_MS = 250;

const LEVEL_CHOICES: readonly (readonly [LevelChoice, string])[] = [
  ['all', 'All levels'],
  ['error', 'Errors'],
  ['warn', 'Warnings and errors'],
  ['info', 'Info and above'],
  ['debug', 'Debug and above'],
  ['none', 'No level'],
];

export interface LogViewHooks {
  /** The scroll container (the preview pane). */
  readonly root: HTMLElement;
  /** The filter changed: prepare and commit again. */
  readonly changed: () => void;
  /** Scrolls the pane without this counting as the reader's own scrolling. */
  readonly scrollTo: (top: number) => void;
  /** Other rows are elements now (the change marks are drawn again). */
  readonly rendered: () => void;
  readonly announce: (text: string) => void;
  readonly slicing: Slicing;
}

export interface PreparedLog {
  readonly docId: string;
  readonly result: FilterResult;
}

interface Row {
  readonly line: number;
  readonly element: HTMLElement;
  /** The line and level the element was filled with. */
  source: string;
  level: string;
  summary: JsonSummary;
  textCell: HTMLElement;
  detailCell: HTMLElement | undefined;
}

interface Opened {
  limit: number;
  height: number;
}

interface Place {
  readonly line: number;
  /** How far the row's top is above the first visible pixel, in the list's pixels. */
  readonly offset: number;
}

function formatCount(n: number): string {
  return n.toLocaleString('en-US');
}

export class LogView {
  readonly element: HTMLElement;
  readonly #hooks: LogViewHooks;
  readonly #root: HTMLElement;
  readonly #bar: HTMLElement;
  readonly #text: HTMLInputElement;
  readonly #level: HTMLSelectElement;
  readonly #field: HTMLInputElement;
  readonly #value: HTMLInputElement;
  readonly #summary: HTMLElement;
  readonly #goToEnd: HTMLButtonElement;
  readonly #list: HTMLElement;
  readonly #empty: HTMLElement;
  readonly #probe: HTMLElement;
  readonly #onCopy: (e: ClipboardEvent) => void;

  #docId: string | undefined;
  #filter: LogFilter = NO_FILTER;
  /** The filter of each document shown so far, for when it is shown again. */
  readonly #filters = new Map<string, LogFilter>();
  /** The document `#filter` and the boxes belong to. */
  #filterDocId: string | undefined;
  #result: FilterResult;
  #layout = new RowLayout(ROW_HEIGHT, 0);
  /** Kept lines in front of the first row, when there are more than fit in the list. */
  #offset = 0;
  #zoom = 1;
  #columns = FALLBACK_COLUMNS;
  readonly #rows = new Map<number, Row>();
  readonly #opened = new Map<number, Opened>();
  /** The row the arrow keys start from. */
  #active: number | undefined;
  #follow = false;
  #atEnd = true;
  #place: Place = { line: 0, offset: 0 };
  /** The number of the last job; an older one that is still running stops. */
  #job = 0;
  #busyTimer: ReturnType<typeof setTimeout> | undefined;

  constructor(doc: Document, hooks: LogViewHooks) {
    this.#hooks = hooks;
    this.#root = hooks.root;
    this.#result = { index: new LogIndex('log'), filter: NO_FILTER, lines: undefined, withoutLevel: 0 };
    const el = (tag: string, className: string): HTMLElement => {
      const e = doc.createElement(tag);
      e.className = className;
      return e;
    };
    const box = (label: string, className: string): HTMLInputElement => {
      const input = el('input', className) as HTMLInputElement;
      input.type = 'search';
      input.placeholder = label;
      input.setAttribute('aria-label', label);
      input.spellcheck = false;
      input.autocomplete = 'off';
      input.maxLength = 1000;
      return input;
    };

    this.element = el('div', 'folio-log');
    this.#bar = el('div', 'folio-log-bar');
    this.#bar.setAttribute('role', 'search');
    this.#bar.setAttribute('aria-label', 'Filter the log');
    this.#text = box('Filter lines', 'folio-log-filter');
    this.#level = el('select', 'folio-log-levels') as HTMLSelectElement;
    this.#level.setAttribute('aria-label', 'Level');
    for (const [value, label] of LEVEL_CHOICES) {
      const option = doc.createElement('option');
      option.value = value;
      option.textContent = label;
      this.#level.append(option);
    }

    this.#field = box('Field', 'folio-log-field');
    this.#field.title = 'The name of a field; use dots for a field in an object, such as user.id';
    this.#value = box('Value', 'folio-log-value');
    this.#value.title = 'Text is found anywhere in the value; a number must be the same';
    this.#summary = el('span', 'folio-log-summary');
    this.#goToEnd = el('button', 'folio-log-end') as HTMLButtonElement;
    this.#goToEnd.type = 'button';
    this.#goToEnd.textContent = 'Following paused. Go to end';
    this.#bar.append(this.#text, this.#level, this.#field, this.#value, this.#summary, this.#goToEnd);

    this.#list = el('div', 'folio-log-rows');
    this.#list.setAttribute('role', 'treegrid');
    this.#list.setAttribute('aria-label', 'Lines of the log');
    this.#list.setAttribute('aria-readonly', 'true');
    this.#empty = el('p', 'folio-log-empty');
    this.#probe = el('span', 'folio-log-probe');
    this.#probe.setAttribute('aria-hidden', 'true');
    this.#probe.textContent = 'x'.repeat(100);
    this.element.append(this.#bar, this.#empty, this.#list, this.#probe);

    this.#bar.addEventListener('input', () => {
      this.#filterChanged();
    });
    this.#bar.addEventListener('keydown', (e) => {
      if (usedByInputMethod(e) || e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return;
      if (e.key === 'ArrowDown' && e.target !== this.#level) {
        e.preventDefault();
        this.#moveTo(this.#activePosition());
      } else if (e.key === 'Escape' && e.target instanceof HTMLInputElement && e.target.value !== '') {
        // Emptied here: Chromium would do it by itself for a search box, WebKit does not. The change marks stay.
        e.preventDefault();
        e.stopPropagation();
        e.target.value = '';
        this.#filterChanged();
      }
    });
    this.#goToEnd.addEventListener('click', () => {
      this.#moveTo(this.#layout.count - 1);
      this.#toEnd();
    });
    this.#list.addEventListener('click', (e) => {
      if (!(e.target instanceof Element)) return;
      const row = this.#rowOf(e.target);
      if (row === undefined) return;
      if (e.target.closest('.folio-log-toggle') !== null) this.#toggle(row.line);
      else if (e.target.closest('.folio-log-more button') !== null) this.#showMore(row.line);
    });
    this.#list.addEventListener('focusin', (e) => {
      const row = e.target instanceof Element ? this.#rowOf(e.target) : undefined;
      if (row === undefined) return;
      this.#active = row.line;
      this.#syncTabStop();
    });
    this.#list.addEventListener('keydown', (e) => {
      if (this.#onKey(e)) {
        e.preventDefault();
        e.stopPropagation();
      }
    });
    this.#onCopy = (e) => {
      if (e.defaultPrevented || e.clipboardData === null || e.target instanceof HTMLInputElement) return;
      const text = this.selectedText();
      if (text === undefined) return;
      e.clipboardData.setData('text/plain', text);
      e.preventDefault();
    };
    doc.addEventListener('copy', this.#onCopy);
  }

  // ---- Reading and showing -----------------------------------------------------------------------

  /**
   * Reads `text` (line breaks: `\n`) and applies the filter, in slices. Resolves with undefined when a newer call, a new filter or
   * {@link clear} made it useless. What is shown does not change.
   */
  async prepare(docId: string, kind: LogKind, text: string): Promise<PreparedLog | undefined> {
    const job = ++this.#job;
    const cancelled = (): boolean => job !== this.#job;
    this.#useFilterOf(docId);
    const previous = docId === this.#docId ? this.#result : undefined;
    this.#busyTimer ??= setTimeout(() => {
      this.#busyTimer = undefined;
      this.#summary.textContent = 'Reading the lines...';
    }, BUSY_MS);
    // The same text again (only the filter changed): the lines are known.
    const index = previous?.index.kind === kind && previous.index.text === text ? previous.index : await runSliced(buildIndex(kind, text, previous?.index), this.#hooks.slicing, cancelled);
    if (index === undefined) return undefined;
    const filter = kind === 'jsonl' ? this.#filter : { ...this.#filter, field: '', value: '' };
    const result = await runSliced(filterLines(index, filter, previous), this.#hooks.slicing, cancelled);
    return result === undefined ? undefined : { docId, result };
  }

  /** Shows what {@link prepare} made. With `follow`, a view that shows the end goes on showing it (ADR 0846). */
  commit(prepared: PreparedLog, follow: boolean): void {
    this.#stopBusy();
    const first = prepared.docId !== this.#docId;
    if (first) this.#forget();
    const toEnd = follow && (first || this.#atEnd);
    const place = this.#place;
    const before = this.#result.index;
    const { index, filter } = prepared.result;
    const filterChanged = !first && !sameFilter(filter, this.#result.filter);
    this.#docId = prepared.docId;
    this.#follow = follow;
    this.#result = prepared.result;
    if (this.element.parentNode === null) this.#root.append(this.element);
    this.#field.hidden = this.#value.hidden = index.kind !== 'jsonl';
    this.#list.classList.toggle('folio-log-json', index.kind === 'jsonl');

    if (index !== before) {
      for (const line of [...this.#opened.keys()]) if (line >= index.shared && (line >= index.count || index.line(line) !== before.line(line))) this.#opened.delete(line);
      for (const row of this.#rows.values()) if (row.line >= index.shared && row.line < index.count) this.#refill(row);
    }

    this.#lay();
    this.#showSummary();
    if (toEnd) this.#toEnd();
    else if (!first) this.#goToPlace(place);
    this.render();
    if (filterChanged) this.#hooks.announce(this.#summary.textContent);
  }

  /** Empties the view and takes it out of the pane (another document, a notice). */
  clear(): void {
    this.#job++;
    this.#stopBusy();
    this.#forget();
    this.element.remove();
  }

  dispose(): void {
    this.clear();
    this.element.ownerDocument.removeEventListener('copy', this.#onCopy);
  }

  #forget(): void {
    for (const row of this.#rows.values()) row.element.remove();
    this.#rows.clear();
    this.#opened.clear();
    this.#active = undefined;
    this.#docId = undefined;
    this.#offset = 0;
    this.#layout = new RowLayout(ROW_HEIGHT, 0);
    this.#result = { index: new LogIndex('log'), filter: NO_FILTER, lines: undefined, withoutLevel: 0 };
    this.#place = { line: 0, offset: 0 };
    this.#atEnd = true;
  }

  #useFilterOf(docId: string): void {
    if (docId === this.#filterDocId) return;
    this.#filterDocId = docId;
    this.#filter = this.#filters.get(docId) ?? NO_FILTER;
    this.#text.value = this.#filter.text;
    this.#level.value = this.#filter.level;
    this.#field.value = this.#filter.field;
    this.#value.value = this.#filter.value;
  }

  #filterChanged(): void {
    const next: LogFilter = { text: this.#text.value, level: this.#level.value as LevelChoice, field: this.#field.value, value: this.#value.value };
    if (sameFilter(next, this.#filter)) return;
    this.#filter = next;
    if (this.#filterDocId !== undefined) this.#filters.set(this.#filterDocId, next);
    this.#job++; // a filter that is still running is for the old choice
    this.#hooks.changed();
  }

  #stopBusy(): void {
    if (this.#busyTimer !== undefined) clearTimeout(this.#busyTimer);
    this.#busyTimer = undefined;
  }

  /** "1,234 lines" or "12 of 1,234 lines", and what else is not shown. */
  #showSummary(): void {
    const { index, lines, withoutLevel, filter } = this.#result;
    const total = `${formatCount(index.count)} ${index.count === 1 ? 'line' : 'lines'}`;
    const parts = [lines === undefined ? total : `${formatCount(lines.length)} of ${total}`];
    if (withoutLevel > 0) parts.push(`${formatCount(withoutLevel)} without a level not shown`);
    if (this.#offset > 0) parts.push(`showing the last ${formatCount(this.#layout.count)}`);
    this.#summary.textContent = parts.join(', ');
    this.#list.hidden = this.#layout.count === 0;
    this.#empty.hidden = this.#layout.count > 0;
    this.#empty.textContent = isFiltering(filter) && index.count > 0 ? 'No line matches the filter.' : 'The file has no lines.';
  }

  // ---- Lines and rows ----------------------------------------------------------------------------

  /** The line of row `position`. */
  #lineAt(position: number): number {
    const at = position + this.#offset;
    return this.#result.lines === undefined ? at : (this.#result.lines[at] ?? 0);
  }

  /** The row of `line`, or of the next line that has one; `count` when there is none. */
  #positionOf(line: number): number {
    const { lines } = this.#result;
    const at = lines === undefined ? line : line === 0 ? 0 : upperBound(lines, lines.length, line - 1);
    return Math.min(Math.max(0, at - this.#offset), this.#layout.count);
  }

  #isShown(line: number): boolean {
    const position = this.#positionOf(line);
    return position < this.#layout.count && this.#lineAt(position) === line;
  }

  /** The layout from the kept lines, the opened rows, the zoom and the screen. */
  #lay(): void {
    const view = this.element.ownerDocument.defaultView;
    const zoom = view === null ? 1 : Number.parseFloat(view.getComputedStyle(this.element).getPropertyValue('zoom'));
    this.#zoom = Number.isFinite(zoom) && zoom > 0 ? zoom : 1;
    const total = this.#result.lines?.length ?? this.#result.index.count;
    const count = Math.min(total, rowLimit(ROW_HEIGHT, this.#zoom, view?.devicePixelRatio ?? 1));
    this.#offset = total - count;
    this.#layout = new RowLayout(ROW_HEIGHT, count); // so that `#positionOf` knows the count
    const heights = [...this.#opened]
      .filter(([line]) => this.#isShown(line))
      .map(([line, opened]) => [this.#positionOf(line), opened.height] as const)
      .sort((a, b) => a[0] - b[0]);
    this.#layout = new RowLayout(ROW_HEIGHT, count, heights);
    const height = `${String(this.#layout.height)}px`;
    if (this.#list.style.height !== height) this.#list.style.height = height;
    this.#list.setAttribute('aria-rowcount', String(count));
  }

  /** Makes elements for the rows in view, and drops the ones that are not needed. */
  render(): void {
    if (this.#docId === undefined) return;
    // An opened row has its height only once it is an element; its neighbours then move, and others may come into view.
    for (let pass = 0; pass < 4; pass++) {
      this.#placeRows();
      if (!this.#measure()) break;
      const place = this.#place;
      this.#lay();
      if (this.#follow && this.#atEnd) this.#toEnd();
      else this.#goToPlace(place);
    }

    this.#syncTabStop();
    this.#notePlace();
    this.#hooks.rendered();
  }

  /** The visible part of the list, in its own pixels. */
  #window(): { top: number; height: number } {
    const height = this.#root.clientHeight || FALLBACK_HEIGHT;
    return { top: this.#root.scrollTop / this.#zoom, height: Math.max(0, height - this.#barHeight()) / this.#zoom };
  }

  #barHeight(): number {
    return this.#bar.getBoundingClientRect().height;
  }

  #placeRows(): void {
    const { top, height } = this.#window();
    const count = this.#layout.count;
    const from = Math.max(0, this.#layout.rowAt(top) - OVERSCAN);
    const to = Math.min(count, this.#layout.rowAt(top + height) + 1 + OVERSCAN);
    const wanted = new Set<number>();
    for (let i = from; i < to; i++) wanted.add(this.#lineAt(i));
    const focused = this.#focusedRow();
    for (const line of [focused?.line, ...this.#selectionEnds()]) if (line !== undefined && this.#isShown(line)) wanted.add(line);

    const lost = focused !== undefined && !wanted.has(focused.line);
    for (const [line, row] of this.#rows) {
      if (wanted.has(line)) continue;
      row.element.remove();
      this.#rows.delete(line);
    }

    // New rows go between the ones that are there: those never move, or they would lose the focus and the selection.
    let next = this.#list.firstElementChild;
    for (const line of [...wanted].sort((a, b) => a - b)) {
      let row = this.#rows.get(line);
      if (row === undefined) {
        row = this.#createRow(line);
        this.#rows.set(line, row);
        this.#list.insertBefore(row.element, next);
      } else {
        next = row.element.nextElementSibling;
      }

      const position = this.#positionOf(line);
      const y = `${String(this.#layout.topOf(position))}px`;
      if (row.element.style.top !== y) row.element.style.top = y;
      const index = String(position + 1);
      if (row.element.getAttribute('aria-rowindex') !== index) row.element.setAttribute('aria-rowindex', index);
    }

    if (lost) {
      // The focused line is gone (a rewritten file, a filter): the keyboard stays in the view.
      this.#active = undefined;
      const row = this.#rows.get(this.#lineAt(Math.min(this.#layout.rowAt(top), Math.max(0, count - 1))));
      (row?.element ?? this.#root).focus({ preventScroll: true });
    }
  }

  /** Reads the width of the rows and the heights of the opened ones; true when a height was not as expected. */
  #measure(): boolean {
    const sample = [...this.#rows.values()].find((r) => !this.#opened.has(r.line));
    const width = sample?.textCell.clientWidth ?? 0;
    const char = this.#probe.offsetWidth / 100;
    const columns = width > 0 && char > 0 ? Math.floor(width / char) : this.#columns;
    if (columns !== this.#columns) {
      this.#columns = columns;
      for (const row of this.#rows.values()) this.#syncOpenable(row);
    }

    let changed = false;
    for (const [line, opened] of this.#opened) {
      const height = this.#rows.get(line)?.element.offsetHeight ?? 0;
      if (height === 0 || Math.abs(height - opened.height) < 1) continue;
      opened.height = height;
      changed = true;
    }

    return changed;
  }

  // ---- One row -----------------------------------------------------------------------------------

  #createRow(line: number): Row {
    const element = this.element.ownerDocument.createElement('div');
    element.className = 'folio-log-row';
    element.setAttribute('role', 'row');
    element.setAttribute('aria-level', '1');
    element.tabIndex = -1;
    element.dataset['folioLine'] = String(line + 1);
    const row: Row = { line, element, source: '', level: '', summary: { json: false, time: '', text: '' }, textCell: element, detailCell: undefined };
    this.#fill(row);
    return row;
  }

  /** Fills the row again when its line or level is not what it was filled with. */
  #refill(row: Row): void {
    if (row.source !== this.#result.index.line(row.line) || row.level !== this.#levelKey(row.line)) this.#fill(row);
  }

  #levelKey(line: number): string {
    const { index } = this.#result;
    return `${String(index.level(line))}${index.continues(line) ? '+' : ''}`;
  }

  #fill(row: Row): void {
    const doc = this.element.ownerDocument;
    const { index } = this.#result;
    const source = index.line(row.line);
    const opened = this.#opened.get(row.line);
    row.source = source;
    row.level = this.#levelKey(row.line);
    row.summary = index.kind === 'jsonl' ? summarize(source) : { json: false, time: '', text: displayText(source) };
    const cell = (className: string, text: string): HTMLElement => {
      const e = doc.createElement('span');
      e.className = className;
      e.setAttribute('role', 'gridcell');
      e.textContent = text;
      return e;
    };

    const toggle = doc.createElement('span');
    toggle.className = 'folio-log-toggle';
    toggle.setAttribute('aria-hidden', 'true');
    const number = cell('folio-log-number', String(row.line + 1));
    const level = index.level(row.line);
    const continues = index.continues(row.line);
    const raw = index.kind === 'jsonl' && !row.summary.json && source.trim() !== '';
    const label = LEVEL_LABELS[level] ?? '';
    const mark = cell('folio-log-level', raw ? 'Text' : continues ? '\u21b3' : label);
    if (raw) {
      mark.title = 'Not a complete JSON value: shown as it is';
    } else if (continues) {
      mark.title = `${label}, continued from above`;
      mark.setAttribute('aria-label', mark.title);
    }

    row.element.dataset['folioLevel'] = continues ? '' : label.toLowerCase();
    const cells = [toggle, number, mark];
    if (row.summary.time !== '') cells.push(cell('folio-log-time', cut(row.summary.time, 100)));
    // Opened, a line of text shows all of itself in its cell; JSON keeps its summary and gets the whole value below.
    const whole = opened !== undefined && !row.summary.json;
    row.textCell = cell(whole ? 'folio-log-text folio-log-whole' : 'folio-log-text', cut(row.summary.text, whole ? opened.limit : ROW_CHARS));
    cells.push(row.textCell);
    row.detailCell = undefined;
    let complete = !whole || row.summary.text.length <= opened.limit;
    if (opened !== undefined && row.summary.json) {
      const pretty = prettyJson(source, opened.limit);
      complete = pretty.complete;
      row.detailCell = cell('folio-log-detail', cut(pretty.text, opened.limit));
      cells.push(row.detailCell);
    }

    if (opened !== undefined && !complete) {
      const more = cell('folio-log-more', `The first ${formatCount(opened.limit)} characters. `);
      const button = doc.createElement('button');
      button.type = 'button';
      button.textContent = `Show ${formatCount(OPEN_CHARS)} more`;
      more.append(button);
      cells.push(more);
    }

    const refocus = row.element.contains(doc.activeElement) && doc.activeElement !== row.element;
    row.element.replaceChildren(...cells);
    this.#syncOpenable(row);
    if (refocus) row.element.focus({ preventScroll: true });
  }

  /** JSON can always be opened; text only when it does not fit in its row. */
  #openable(row: Row): boolean {
    return row.summary.json || this.#opened.has(row.line) || row.summary.text.length > ROW_CHARS || widerThan(row.summary.text, this.#columns);
  }

  #syncOpenable(row: Row): void {
    const openable = this.#openable(row);
    row.element.classList.toggle('folio-log-openable', openable);
    if (openable) row.element.setAttribute('aria-expanded', String(this.#opened.has(row.line)));
    else row.element.removeAttribute('aria-expanded');
  }

  #toggle(line: number, open = !this.#opened.has(line)): void {
    const row = this.#rows.get(line);
    if (row === undefined || open === this.#opened.has(line) || !this.#openable(row)) return;
    if (open) this.#opened.set(line, { limit: OPEN_CHARS, height: ROW_HEIGHT });
    else this.#opened.delete(line);
    this.#rowChanged(row);
  }

  #showMore(line: number): void {
    const row = this.#rows.get(line);
    const opened = this.#opened.get(line);
    if (row === undefined || opened === undefined) return;
    opened.limit += OPEN_CHARS;
    this.#rowChanged(row);
  }

  /** The reader opened or closed a row: it stays where it is, also at the end of a log that is followed. */
  #rowChanged(row: Row): void {
    this.#fill(row);
    const place = this.#place;
    this.#atEnd = false;
    this.#lay();
    this.#goToPlace(place);
    this.render();
  }

  // ---- Scrolling ---------------------------------------------------------------------------------

  /** The pane was scrolled. */
  scrolled(): void {
    if (this.#docId === undefined || (this.#root.clientHeight === 0 && this.#root.scrollTop === 0 && this.#place.line > 0)) return; // hidden
    this.#notePlace();
    this.render();
  }

  /** The size of the pane, the zoom or the text size changed, or the pane is shown again: the same rows stay in view. */
  relayout(): void {
    if (this.#docId === undefined || this.#root.clientHeight === 0) return;
    const place = this.#place;
    const toEnd = this.#follow && this.#atEnd;
    this.#lay();
    if (toEnd) this.#toEnd();
    else this.#goToPlace(place);
    this.render();
  }

  #notePlace(): void {
    const top = this.#root.scrollTop / this.#zoom;
    const position = this.#layout.rowAt(top);
    this.#place = { line: this.#lineAt(position), offset: top - this.#layout.topOf(position) };
    this.#atEnd = this.#root.scrollTop + this.#root.clientHeight >= this.#root.scrollHeight - (ROW_HEIGHT * this.#zoom) / 2;
    this.#goToEnd.classList.toggle('folio-log-paused', this.#follow && !this.#atEnd);
  }

  #goToPlace(place: Place): void {
    const position = this.#positionOf(place.line);
    const same = position < this.#layout.count && this.#lineAt(position) === place.line;
    const top = (this.#layout.topOf(position) + (same ? place.offset : 0)) * this.#zoom;
    if (Math.abs(this.#root.scrollTop - top) >= 0.5) this.#hooks.scrollTo(top);
  }

  #toEnd(): void {
    this.#atEnd = true;
    this.#hooks.scrollTo(this.#root.scrollHeight - this.#root.clientHeight);
  }

  /** True while a filter is on: the rows are not the lines one by one, so scroll sync is off. */
  get filtering(): boolean {
    return this.#result.lines !== undefined;
  }

  get atEnd(): boolean {
    return this.#atEnd;
  }

  /** The fractional source line (from 1) at scroll position `top` of the pane. */
  sourceLineAt(top: number): number {
    const y = top / this.#zoom;
    const position = this.#layout.rowAt(y);
    const height = this.#layout.topOf(position + 1) - this.#layout.topOf(position);
    return this.#lineAt(position) + 1 + Math.min(1, Math.max(0, height > 0 ? (y - this.#layout.topOf(position)) / height : 0));
  }

  /** The scroll position that has the fractional source line `line` at the top. */
  topForSourceLine(line: number): number {
    const position = this.#positionOf(Math.max(0, Math.floor(line) - 1));
    const top = this.#layout.topOf(position);
    const height = position < this.#layout.count ? this.#layout.topOf(position + 1) - top : 0;
    return (top + (line - Math.floor(line)) * height) * this.#zoom;
  }

  // ---- Keyboard ----------------------------------------------------------------------------------

  #focusedRow(): Row | undefined {
    const active = this.element.ownerDocument.activeElement;
    return active !== null && this.#list.contains(active) ? this.#rowOf(active) : undefined;
  }

  #rowOf(node: Node): Row | undefined {
    const element = (node instanceof Element ? node : node.parentElement)?.closest<HTMLElement>('.folio-log-row');
    return element == null || !this.#list.contains(element) ? undefined : this.#rows.get(Number(element.dataset['folioLine']) - 1);
  }

  /** The row the keys start from: the active one, else the first in view. */
  #activePosition(): number {
    if (this.#active !== undefined && this.#isShown(this.#active)) return this.#positionOf(this.#active);
    const { top } = this.#window();
    const position = this.#layout.rowAt(top);
    return this.#layout.topOf(position) < top - 1 ? Math.min(position + 1, this.#layout.count - 1) : position;
  }

  /** One row is a tab stop: the active one, else the first in view. */
  #syncTabStop(): void {
    if (this.#layout.count === 0) return;
    const line = this.#lineAt(this.#activePosition());
    const stop = this.#rows.has(line) ? line : this.#lineAt(this.#layout.rowAt(this.#window().top));
    for (const row of this.#rows.values()) {
      const index = row.line === stop ? 0 : -1;
      if (row.element.tabIndex !== index) row.element.tabIndex = index;
    }
  }

  /** Moves the focus to row `position`, scrolling only as far as needed. */
  #moveTo(position: number): void {
    if (this.#layout.count === 0) return;
    const target = Math.min(Math.max(0, position), this.#layout.count - 1);
    const line = this.#lineAt(target);
    const { top, height } = this.#window();
    const rowTop = this.#layout.topOf(target);
    const rowBottom = this.#layout.topOf(target + 1);
    if (rowTop < top || rowBottom - rowTop > height) this.#root.scrollTop = rowTop * this.#zoom;
    else if (rowBottom > top + height) this.#root.scrollTop = Math.ceil((rowBottom - height) * this.#zoom);
    this.#active = line;
    this.scrolled();
    this.#rows.get(line)?.element.focus({ preventScroll: true });
  }

  #onKey(e: KeyboardEvent): boolean {
    const row = e.target instanceof Element ? this.#rowOf(e.target) : undefined;
    if (e.isComposing || row === undefined || e.altKey || hasWin(e)) return false;
    if (hasCtrl(e)) {
      if (e.key.toLowerCase() !== 'a' || e.shiftKey) return false;
      this.selectAll();
      return true;
    }

    if (e.shiftKey || e.target !== row.element) return false; // the "Show more" button has its own keys
    const position = this.#positionOf(row.line);
    const page = Math.max(1, Math.floor(this.#window().height / ROW_HEIGHT) - 1);
    switch (e.key) {
      case 'ArrowDown':
        this.#moveTo(position + 1);
        return true;
      case 'ArrowUp':
        this.#moveTo(position - 1);
        return true;
      case 'PageDown':
        this.#moveTo(position + page);
        return true;
      case 'PageUp':
        this.#moveTo(position - page);
        return true;
      case 'Home':
        this.#moveTo(0);
        return true;
      case 'End':
        this.#moveTo(this.#layout.count - 1);
        return true;
      case 'Enter':
      case ' ':
        this.#toggle(row.line);
        return true;
      case 'ArrowRight':
        this.#toggle(row.line, true);
        return true;
      case 'ArrowLeft':
        this.#toggle(row.line, false);
        return true;
      default:
        return false;
    }
  }

  /** Edit > Find: the filter box, with `query` in it when there is one. A find bar would see only the rows on screen. */
  focusFilter(query?: string): void {
    if (query !== undefined && query !== '') {
      this.#text.value = query;
      this.#filterChanged();
    }

    this.#text.focus({ preventScroll: true });
    this.#text.select();
  }

  /** Find Next and Find Previous: the next or previous row, which with a filter is the next or previous match. */
  step(forward: boolean): void {
    this.#moveTo(this.#active === undefined ? this.#activePosition() : this.#activePosition() + (forward ? 1 : -1));
  }

  // ---- Change marks (ADR 0834) -------------------------------------------------------------------

  /** The rows on screen whose line is in `runs`. */
  rowsChangedBy(runs: readonly LineRange[]): HTMLElement[] {
    if (runs.length === 0) return [];
    return [...this.#rows.values()].filter((row) => runs.some((r) => r.start <= row.line + 1 && r.end >= row.line + 1)).map((row) => row.element);
  }

  /** F8: goes to the next (1) or previous (-1) of `runs` that has a row; `first`: the first one. False when none has. */
  goToRun(runs: readonly LineRange[], dir: 1 | -1, first: boolean): boolean {
    if (this.#layout.count === 0) return false;
    let line = first ? 0 : this.#lineAt(this.#activePosition()) + (this.#active === undefined ? 0 : 1);
    for (let tries = 0; tries < runs.length; tries++) {
      const run = stepRun(runs, line, dir);
      if (run === undefined) return false;
      const position = this.#positionOf(run.start - 1);
      if (position < this.#layout.count && this.#lineAt(position) < run.end) {
        this.#moveTo(position);
        return true;
      }

      line = run.start;
    }

    return false;
  }

  // ---- Selection and copying ---------------------------------------------------------------------

  /** The selection, when both its ends are in the list. */
  #selection(): Range | undefined {
    const selection = this.element.ownerDocument.getSelection();
    if (selection === null || selection.isCollapsed || selection.rangeCount === 0) return undefined;
    const range = selection.getRangeAt(0);
    return this.#list.contains(range.startContainer) && this.#list.contains(range.endContainer) ? range : undefined;
  }

  /** The lines a selection starts and ends in. */
  #selectionEnds(): (number | undefined)[] {
    const range = this.#selection();
    return range === undefined ? [] : [this.#rowOf(range.startContainer)?.line, this.#rowOf(range.endContainer)?.line];
  }

  selectAll(): void {
    this.element.ownerDocument.getSelection()?.selectAllChildren(this.#list);
  }

  /**
   * The selected text, also of selected rows that are not elements now, and of the part of a line its row had no room for. A selection of the
   * whole list (Select All) is every line the filter keeps. Undefined when nothing in the list is selected.
   */
  selectedText(): string | undefined {
    const range = this.#selection();
    if (range === undefined) return undefined;
    const from = this.#rowOf(range.startContainer);
    const to = this.#rowOf(range.endContainer);
    const first = from === undefined ? 0 : this.#positionOf(from.line);
    const last = to === undefined ? this.#layout.count - 1 : this.#positionOf(to.line);
    const out: string[] = [];
    for (let i = first; i <= last; i++) {
      const line = this.#lineAt(i);
      const row = line === from?.line ? from : line === to?.line ? to : undefined;
      out.push(row === undefined ? this.#lineText(line) : this.#selectedPart(row, range));
    }

    return out.join('\n');
  }

  #lineText(line: number): string {
    const { index } = this.#result;
    const source = index.line(line);
    if (index.kind === 'log') return displayText(source);
    const summary = summarize(source);
    return this.#joined([summary.time, index.continues(line) ? '' : (LEVEL_LABELS[index.level(line)] ?? ''), summary.text]);
  }

  #joined(parts: readonly string[]): string {
    return parts.filter((p) => p !== '').join(' ');
  }

  #selectedPart(row: Row, range: Range): string {
    const parts: string[] = [];
    const time = row.element.querySelector('.folio-log-time');
    if (time !== null) parts.push(part(time, range, row.summary.time));
    const level = row.element.querySelector('.folio-log-level');
    if (row.summary.json && level !== null) parts.push(part(level, range, level.textContent));
    parts.push(part(row.textCell, range, row.summary.text));
    const head = this.#joined(parts);
    if (row.detailCell === undefined) return head;
    const detail = part(row.detailCell, range, prettyJson(row.source, Number.POSITIVE_INFINITY).text);
    return detail === '' ? head : head === '' ? detail : `${head}\n${detail}`;
  }
}

/** The part of `cell` in `range`, cut out of `full`, the text the cell shows the start of. A range that goes on after the cell takes all the rest. */
function part(cell: Element, range: Range, full: string): string {
  if (!range.intersectsNode(cell)) return '';
  const start = cell.contains(range.startContainer) ? offsetIn(cell, range.startContainer, range.startOffset) : 0;
  const end = cell.contains(range.endContainer) ? offsetIn(cell, range.endContainer, range.endOffset) : full.length;
  return full.slice(start, end);
}

/** A cell has one text node, so a place in it is a character, or the cell's start or end. */
function offsetIn(cell: Element, node: Node, offset: number): number {
  return node === cell ? (offset === 0 ? 0 : cell.textContent.length) : offset;
}

/** True when `text` may need more than `columns` columns of the fixed-width font. Errs towards yes. */
function widerThan(text: string, columns: number): boolean {
  let width = 0;
  for (let i = 0; i < text.length; i++) {
    const c = text.charCodeAt(i);
    width += c === 9 ? 8 : c >= 0x300 ? 2 : 1;
    if (width > columns) return true;
  }

  return false;
}
