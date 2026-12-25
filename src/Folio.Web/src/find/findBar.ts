/**
 * The find bar of the rendered view (folio-6ov, ADR 0824): a search landmark at the top right of the preview pane with a text
 * box, the match count ("3 of 12", read out through a live region), Previous and Next, Match case, Whole word and Close.
 * Enter and Shift+Enter move, Esc closes and gives the keyboard back to the preview. F3, Shift+F3, Ctrl+F and Ctrl+H are the
 * host's commands (forwarded by the page, ADR 0123); they come back here through `editor.action` (see findCommands.ts).
 *
 * The bar sits in a zero-height sticky dock that is the preview pane's first child, so it stays in view while the pane
 * scrolls and takes no room from the document. It never changes the rendered document: matches are painted with the CSS
 * Custom Highlight API (previewFind.ts). While it is open a mutation observer recounts after every re-render (an agent
 * rewrote the file, a diagram finished drawing), keeping the query and not moving the view.
 */
import { usedByInputMethod } from '../editor/composing';
import { PreviewFinder } from './previewFind';
import { formatCount, type FindOptions } from './textSearch';

/** Recount this long after the last change to the rendered view, so a burst of patches costs one search. */
const REFRESH_DELAY_MS = 80;

/** Search this long after the last keystroke in the box. */
const TYPING_DELAY_MS = 60;

export interface FindBarOptions {
  /** The preview pane: the scroll container whose rendered content is searched. */
  readonly root: HTMLElement;
  /** Where the keyboard goes when the bar closes (the preview pane by default). */
  readonly restoreFocus?: () => void;
}

export class PreviewFindBar {
  readonly element: HTMLElement;
  readonly #root: HTMLElement;
  readonly #dock: HTMLElement;
  readonly #input: HTMLInputElement;
  readonly #count: HTMLElement;
  readonly #caseButton: HTMLButtonElement;
  readonly #wordButton: HTMLButtonElement;
  readonly #finder: PreviewFinder;
  readonly #observer: MutationObserver;
  readonly #restoreFocus: () => void;
  #options: FindOptions = { matchCase: false, wholeWord: false };
  #refreshTimer: ReturnType<typeof setTimeout> | undefined;
  #typingTimer: ReturnType<typeof setTimeout> | undefined;
  #searched = '';

  constructor(options: FindBarOptions) {
    this.#root = options.root;
    this.#restoreFocus =
      options.restoreFocus ??
      (() => {
        this.#root.focus({ preventScroll: true });
      });
    const doc = this.#root.ownerDocument;
    this.#finder = new PreviewFinder(this.#root);

    this.#dock = doc.createElement('div');
    this.#dock.className = 'folio-find-dock';

    this.element = doc.createElement('div');
    this.element.className = 'folio-find-bar';
    this.element.id = 'folio-find-bar';
    this.element.setAttribute('role', 'search');
    this.element.setAttribute('aria-label', 'Find in rendered view');
    this.element.hidden = true;

    this.#input = doc.createElement('input');
    // A search box: the page's own controls are never text inputs, which the sanitizer strips from documents (tasks.spec.ts
    // checks that none is left in the preview). Esc closes the bar instead of clearing the box (the handler cancels the default).
    this.#input.type = 'search';
    this.#input.className = 'folio-find-input';
    this.#input.setAttribute('aria-label', 'Find');
    this.#input.placeholder = 'Find';
    this.#input.spellcheck = false;
    this.#input.autocomplete = 'off';

    this.#count = doc.createElement('span');
    this.#count.className = 'folio-find-count';
    this.#count.setAttribute('role', 'status');
    this.#count.setAttribute('aria-live', 'polite');
    this.#count.setAttribute('aria-atomic', 'true');

    this.#caseButton = this.#button('folio-find-case', 'case-sensitive', 'Match case');
    this.#caseButton.setAttribute('aria-pressed', 'false');
    this.#wordButton = this.#button('folio-find-word', 'whole-word', 'Whole word');
    this.#wordButton.setAttribute('aria-pressed', 'false');
    const previous = this.#button('folio-find-previous', 'arrow-up', 'Previous match (Shift+Enter)');
    const next = this.#button('folio-find-next', 'arrow-down', 'Next match (Enter)');
    const close = this.#button('folio-find-close', 'close', 'Close (Escape)');

    this.element.append(this.#input, this.#count, this.#caseButton, this.#wordButton, previous, next, close);
    this.#dock.append(this.element);
    this.#root.prepend(this.#dock);

    this.#input.addEventListener('input', () => {
      this.#scheduleSearch();
    });
    this.#input.addEventListener('keydown', (e) => {
      if (usedByInputMethod(e) || e.ctrlKey || e.altKey || e.metaKey) return;
      if (e.key === 'Enter') {
        e.preventDefault();
        this.#move(!e.shiftKey);
      }
    });
    // Esc anywhere in the bar closes it; the preview's own keys (scrolling) are not reached from the bar.
    this.element.addEventListener('keydown', (e) => {
      if (e.key === 'Escape' && !usedByInputMethod(e) && !e.ctrlKey && !e.altKey && !e.metaKey && !e.shiftKey) {
        e.preventDefault();
        e.stopPropagation();
        this.close(true);
      }
    });
    this.#caseButton.addEventListener('click', () => {
      this.#toggle('matchCase', this.#caseButton);
    });
    this.#wordButton.addEventListener('click', () => {
      this.#toggle('wholeWord', this.#wordButton);
    });
    previous.addEventListener('click', () => {
      this.#move(false);
    });
    next.addEventListener('click', () => {
      this.#move(true);
    });
    close.addEventListener('click', () => {
      this.close(true);
    });

    const win = doc.defaultView;
    if (win === null) throw new Error('The preview has no window.');
    this.#observer = new win.MutationObserver((records) => {
      if (records.some((r) => !this.#dock.contains(r.target))) this.#scheduleRefresh();
    });
  }

  /** True while the bar is shown. */
  get open(): boolean {
    return !this.element.hidden;
  }

  /** The text in the box. */
  get query(): string {
    return this.#input.value;
  }

  get options(): FindOptions {
    return this.#options;
  }

  /** The count as shown ("3 of 12"). */
  get countText(): string {
    return this.#count.textContent;
  }

  /**
   * Find (Ctrl+F): shows the bar and gives its box the keyboard with the text selected. `query` replaces the text (and
   * searches); without it, a one-line selection in the rendered view seeds the box, as in a browser.
   */
  show(query?: string): void {
    const seed = query ?? this.#selectionSeed();
    const wasOpen = this.open;
    this.#openBar();
    if (seed !== undefined && seed !== this.#input.value) {
      this.#input.value = seed;
      this.#search(true);
    } else if (!wasOpen && this.#input.value !== '') {
      this.#search(true);
    }

    this.#input.focus({ preventScroll: true });
    this.#input.select();
  }

  /** Find Next (F3) or Find Previous (Shift+F3): moves through the matches; with nothing to search for, does what Find does. */
  step(forward: boolean, query?: string): void {
    if (query !== undefined) {
      this.show(query);
      return;
    }

    if (this.#input.value === '') {
      this.show();
      return;
    }

    if (!this.open) {
      // Reopened by F3 with the last query: the keyboard stays where it is.
      this.#openBar();
      this.#search(true);
      return;
    }

    this.#move(forward);
  }

  /** Hides the bar and removes every highlight; the query is kept for the next Find. */
  close(restoreFocus = false): void {
    if (!this.open) return;
    const hadFocus = this.element.contains(this.element.ownerDocument.activeElement);
    this.element.hidden = true;
    this.#observer.disconnect();
    this.#cancelTimers();
    this.#finder.clear();
    this.#count.textContent = '';
    this.#searched = '';
    if (restoreFocus || hadFocus) this.#restoreFocus();
  }

  dispose(): void {
    this.close();
    this.#dock.remove();
  }

  #openBar(): void {
    if (this.open) return;
    this.element.hidden = false;
    this.#observer.observe(this.#root, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['open', 'hidden'] });
  }

  #button(className: string, icon: string, label: string): HTMLButtonElement {
    const button = this.#root.ownerDocument.createElement('button');
    button.type = 'button';
    button.className = `folio-find-button ${className} codicon codicon-${icon}`;
    button.setAttribute('aria-label', label);
    button.title = label;
    return button;
  }

  #toggle(option: keyof FindOptions, button: HTMLButtonElement): void {
    this.#options = { ...this.#options, [option]: !this.#options[option] };
    button.setAttribute('aria-pressed', String(this.#options[option]));
    this.#search(true);
  }

  #move(forward: boolean): void {
    this.#flushTyping();
    if (this.#searched !== this.#input.value) {
      this.#search(true);
      return;
    }

    const state = this.#finder.step(forward);
    this.#showCount(state.current, state.count, state.truncated);
  }

  #scheduleSearch(): void {
    if (this.#typingTimer !== undefined) clearTimeout(this.#typingTimer);
    this.#typingTimer = setTimeout(() => {
      this.#typingTimer = undefined;
      this.#search(true);
    }, TYPING_DELAY_MS);
  }

  #flushTyping(): void {
    if (this.#typingTimer === undefined) return;
    clearTimeout(this.#typingTimer);
    this.#typingTimer = undefined;
    this.#search(true);
  }

  #search(reveal: boolean): void {
    this.#searched = this.#input.value;
    const state = this.#finder.search(this.#input.value, this.#options, reveal);
    this.#showCount(state.current, state.count, state.truncated);
  }

  #scheduleRefresh(): void {
    if (this.#refreshTimer !== undefined) clearTimeout(this.#refreshTimer);
    this.#refreshTimer = setTimeout(() => {
      this.#refreshTimer = undefined;
      if (!this.open) return;
      const state = this.#finder.refresh(this.#input.value, this.#options);
      this.#showCount(state.current, state.count, state.truncated);
    }, REFRESH_DELAY_MS);
  }

  #cancelTimers(): void {
    if (this.#refreshTimer !== undefined) clearTimeout(this.#refreshTimer);
    if (this.#typingTimer !== undefined) clearTimeout(this.#typingTimer);
    this.#refreshTimer = undefined;
    this.#typingTimer = undefined;
  }

  #showCount(current: number, count: number, truncated: boolean): void {
    const text = formatCount(this.#input.value, current, count, truncated, this.#options);
    if (this.#count.textContent !== text) this.#count.textContent = text;
    this.element.dataset['folioFindCount'] = String(count);
    this.element.classList.toggle('folio-find-none', text === 'No results');
  }

  /** The selected text of the rendered view when it is one non-empty line, else undefined. */
  #selectionSeed(): string | undefined {
    const selection = this.#root.ownerDocument.getSelection();
    if (selection === null || selection.rangeCount === 0 || selection.isCollapsed) return undefined;
    const range = selection.getRangeAt(0);
    if (!this.#root.contains(range.commonAncestorContainer) || this.#dock.contains(range.commonAncestorContainer)) return undefined;
    const text = selection.toString();
    return text.trim() === '' || /[\r\n]/u.test(text) ? undefined : text;
  }
}
