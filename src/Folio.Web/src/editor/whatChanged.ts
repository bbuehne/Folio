/**
 * The "What changed" bar (folio-e33.7, ADR 0352, 0356): a small, non-modal strip at the top of the page that appears when the
 * host reloaded the open document from disk (`doc.applyEdits` with `reason: 'reload'` and `highlight: true`) and offers to
 * show the diff of the text before the reload against the text now. The page keeps the text before the reload itself (the
 * session reads it before it applies the edit), so opening the diff needs no host round trip.
 *
 * Lifetime: it goes away when the user dismisses it (button or Escape), opens the diff, edits the document, a new document
 * opens, or after `visibleMs` (30 s) unless the pointer or keyboard focus is on it. A newer reload replaces it. The text
 * before the reload is dropped whenever the bar hides. While a diff the host opened (`diff.open`) is shown, CSS hides the
 * bar (`changed.css`: it would cover the diff toolbar); it returns when that diff closes, if its lifetime has not run out.
 */
import type { HostChangeListener, ReloadInfo } from './session';
import { nobodyHasKeyboard } from '../views/nobodyHasKeyboard';

export const WHAT_CHANGED_VISIBLE_MS = 30_000;

export interface WhatChangedOptions {
  /** The element the bar is added to (the page's `#app`); it must be a positioned box. */
  host: HTMLElement;
  /** Opens the diff of `previousText` against the live model. May throw (the document is gone); the bar then hides. */
  openDiff: (docId: string, previousText: string) => void;
  /** Gives focus back to the editor or preview when the bar had focus and is dismissed. */
  restoreFocus?: () => void;
  /** How long the bar stays, in milliseconds. */
  visibleMs?: number;
}

export class WhatChanged implements HostChangeListener {
  readonly #host: HTMLElement;
  readonly #bar: HTMLElement;
  readonly #text: HTMLElement;
  readonly #openButton: HTMLButtonElement;
  readonly #dismissButton: HTMLButtonElement;
  readonly #openDiff: WhatChangedOptions['openDiff'];
  readonly #restoreFocus: () => void;
  readonly #visibleMs: number;
  #info: ReloadInfo | undefined;
  #timer: ReturnType<typeof setTimeout> | undefined;
  #hovered = false;

  constructor(options: WhatChangedOptions) {
    this.#host = options.host;
    this.#openDiff = options.openDiff;
    this.#restoreFocus = options.restoreFocus ?? ((): void => undefined);
    this.#visibleMs = options.visibleMs ?? WHAT_CHANGED_VISIBLE_MS;
    const doc = this.#host.ownerDocument;

    this.#bar = doc.createElement('div');
    this.#bar.className = 'folio-whatchanged';
    this.#bar.setAttribute('role', 'group');
    this.#bar.setAttribute('aria-label', 'File reloaded');
    this.#bar.hidden = true;
    this.#text = doc.createElement('span');
    this.#text.className = 'folio-whatchanged-text';
    this.#text.setAttribute('role', 'status');
    this.#openButton = doc.createElement('button');
    this.#openButton.type = 'button';
    this.#openButton.className = 'folio-whatchanged-button';
    this.#openButton.dataset['folioWhatchanged'] = 'open';
    this.#openButton.textContent = 'What changed';
    this.#openButton.title = 'Show the changes the reload made to this document';
    this.#dismissButton = doc.createElement('button');
    this.#dismissButton.type = 'button';
    this.#dismissButton.className = 'folio-whatchanged-button';
    this.#dismissButton.dataset['folioWhatchanged'] = 'dismiss';
    this.#dismissButton.textContent = 'Dismiss';
    this.#dismissButton.title = 'Hide this (Escape)';
    this.#bar.append(this.#text, this.#openButton, this.#dismissButton);
    // First in the page so that Tab from the top of the page reaches it before the editor.
    this.#host.prepend(this.#bar);

    this.#openButton.addEventListener('click', this.#onOpen);
    this.#dismissButton.addEventListener('click', this.#onDismiss);
    // A press with the mouse leaves the keyboard where it is: WebKit would take it from the page and give it to nobody.
    this.#bar.addEventListener('mousedown', (e) => {
      e.preventDefault();
    });
    this.#bar.addEventListener('keydown', this.#onKeyDown);
    this.#bar.addEventListener('mouseenter', this.#onEnter);
    this.#bar.addEventListener('mouseleave', this.#onLeave);
  }

  /** True while the bar is shown (its CSS may still hide it behind a diff). */
  get visible(): boolean {
    return !this.#bar.hidden;
  }

  /** The bar's element (region cycling, ADR 0821: whether focus is inside it). */
  get element(): HTMLElement {
    return this.#bar;
  }

  /** Gives the bar's What changed button the keyboard (region cycling, ADR 0821). False while the bar is hidden. */
  focus(): boolean {
    if (this.#bar.hidden) return false;
    this.#openButton.focus();
    return true;
  }

  reloaded(info: ReloadInfo): void {
    this.#info = info;
    this.#bar.hidden = false;
    this.#text.textContent = 'File reloaded from disk.';
    this.#arm();
  }

  edited(): void {
    this.#hide();
  }

  closed(): void {
    this.#hide();
  }

  dispose(): void {
    this.#hide();
    this.#openButton.removeEventListener('click', this.#onOpen);
    this.#dismissButton.removeEventListener('click', this.#onDismiss);
    this.#bar.removeEventListener('keydown', this.#onKeyDown);
    this.#bar.removeEventListener('mouseenter', this.#onEnter);
    this.#bar.removeEventListener('mouseleave', this.#onLeave);
    this.#bar.remove();
  }

  #hide(): void {
    if (this.#timer !== undefined) clearTimeout(this.#timer);
    this.#timer = undefined;
    this.#info = undefined;
    this.#hovered = false;
    this.#text.textContent = '';
    this.#bar.hidden = true;
  }

  #arm(): void {
    if (this.#timer !== undefined) clearTimeout(this.#timer);
    this.#timer = setTimeout(() => {
      this.#timer = undefined;
      // Never take the bar away from someone who is using it.
      if (this.#hovered || this.#bar.contains(this.#host.ownerDocument.activeElement)) this.#arm();
      else this.#hide();
    }, this.#visibleMs);
  }

  readonly #onOpen = (): void => {
    const info = this.#info;
    if (info === undefined) return;
    this.#hide();
    try {
      this.#openDiff(info.docId, info.previousText);
    } catch (e) {
      console.error('[whatChanged] could not open the diff', e);
    }
  };

  readonly #onDismiss = (): void => {
    const hadFocus = this.#bar.contains(this.#host.ownerDocument.activeElement) || nobodyHasKeyboard(this.#host.ownerDocument);
    this.#hide();
    if (hadFocus) this.#restoreFocus();
  };

  readonly #onKeyDown = (e: KeyboardEvent): void => {
    if (e.key === 'Escape' && !e.ctrlKey && !e.altKey && !e.shiftKey && !e.isComposing) {
      e.preventDefault();
      e.stopPropagation();
      this.#onDismiss();
    }
  };

  readonly #onEnter = (): void => {
    this.#hovered = true;
  };

  readonly #onLeave = (): void => {
    this.#hovered = false;
  };
}
