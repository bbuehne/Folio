/**
 * The note for someone who types in the rendered view (folio-u9nm, ADR 0908): nothing there takes text, and nothing else says so.
 * It explains it and has a button that goes to Raw. What was typed is not kept.
 *
 * It never takes the keyboard. It goes away with its Dismiss button, with Escape, when the view or the document changes, or after
 * `visibleMs` without typing, unless the pointer or the keyboard is on it.
 */
import { usedByInputMethod } from '../editor/composing';
import { typedBy } from '../editor/keyboard';
import { nobodyHasKeyboard } from './nobodyHasKeyboard';

export const TYPING_NOTE_VISIBLE_MS = 15_000;

/** Going to Raw is the host's command; the page waits this long for the view to change before it forgets that the button asked. */
const GO_TO_RAW_MS = 3000;

export interface TypingNoteOptions {
  /** The element the note is added to (the page's `#app`); it must be a positioned box. */
  host: HTMLElement;
  /** Whether typing now is typing in a rendered document that has a raw view to type in. */
  applies: () => boolean;
  /** Asks the host for the raw view. */
  goToRaw: () => void;
  /** Gives the keyboard to the editor, once the raw view is there. */
  focusEditor: () => void;
  /** Gives the keyboard back to the rendered view when the note had it and is dismissed. */
  restoreFocus: () => void;
  visibleMs?: number;
}

/** A character that a page does nothing with. Not the space (it scrolls) and not Backspace, which `typedBy` gives as a control character. */
function typesText(e: KeyboardEvent): boolean {
  const typed = typedBy(e);
  return typed !== undefined && /^[^\s\p{Cc}]$/u.test(typed);
}

function takesText(target: EventTarget | null): boolean {
  return target instanceof HTMLElement && (target.isContentEditable || target.closest('input, textarea, select') !== null);
}

export class TypingNote {
  readonly #options: TypingNoteOptions;
  readonly #view: Window;
  readonly #note: HTMLElement;
  readonly #text: HTMLElement;
  #timer: ReturnType<typeof setTimeout> | undefined;
  #hovered = false;
  #askedForRaw = Number.NEGATIVE_INFINITY;

  constructor(options: TypingNoteOptions) {
    this.#options = options;
    const doc = options.host.ownerDocument;
    this.#view = doc.defaultView as Window;
    this.#note = doc.createElement('div');
    this.#note.className = 'folio-typingnote';
    this.#note.setAttribute('role', 'group');
    this.#note.setAttribute('aria-label', 'Rendered is for reading');
    this.#note.hidden = true;
    this.#text = doc.createElement('span');
    this.#text.setAttribute('role', 'status');
    const button = (name: string, label: string, title: string, act: () => void): HTMLButtonElement => {
      const b = doc.createElement('button');
      b.type = 'button';
      b.className = 'folio-typingnote-button';
      b.dataset['folioTypingnote'] = name;
      b.textContent = label;
      b.title = title;
      b.addEventListener('click', act);
      return b;
    };
    this.#note.append(this.#text, button('raw', 'Go to Raw', 'Show the text, to change it', this.#onRaw), button('dismiss', 'Dismiss', 'Hide this (Escape)', this.#onDismiss));
    // First in the page, like the What changed bar, so that Tab reaches it early.
    options.host.prepend(this.#note);
    // A press with the mouse leaves the keyboard where it is: WebKit would take it from the page and give it to nobody.
    this.#note.addEventListener('mousedown', (e) => {
      e.preventDefault();
    });
    this.#note.addEventListener('mouseenter', () => {
      this.#hovered = true;
    });
    this.#note.addEventListener('mouseleave', () => {
      this.#hovered = false;
    });
    // On the window and not in the capture phase: a key that a view, a box or a shortcut uses never gets here.
    this.#view.addEventListener('keydown', this.#onKeyDown);
  }

  get visible(): boolean {
    return !this.#note.hidden;
  }

  /** The tab's view changed, or another document is there. */
  viewChanged(mode: 'raw' | 'rendered' | 'split'): void {
    this.hide();
    const asked = performance.now() - this.#askedForRaw < GO_TO_RAW_MS;
    this.#askedForRaw = Number.NEGATIVE_INFINITY;
    if (asked && mode === 'raw') this.#options.focusEditor();
  }

  hide(): void {
    if (this.#timer !== undefined) clearTimeout(this.#timer);
    this.#timer = undefined;
    this.#hovered = false;
    this.#text.textContent = '';
    this.#note.hidden = true;
  }

  dispose(): void {
    this.hide();
    this.#view.removeEventListener('keydown', this.#onKeyDown);
    this.#note.remove();
  }

  #hasKeyboard(): boolean {
    return this.#note.contains(this.#note.ownerDocument.activeElement);
  }

  #show(): void {
    if (!this.visible) {
      this.#note.hidden = false;
      this.#text.textContent = 'Rendered is for reading. To type, choose Raw or Split.';
    }

    this.#arm();
  }

  #arm(): void {
    if (this.#timer !== undefined) clearTimeout(this.#timer);
    this.#timer = setTimeout(() => {
      this.#timer = undefined;
      if (this.#hovered || this.#hasKeyboard()) this.#arm();
      else this.hide();
    }, this.#options.visibleMs ?? TYPING_NOTE_VISIBLE_MS);
  }

  readonly #onRaw = (): void => {
    this.#askedForRaw = performance.now();
    this.#options.goToRaw();
  };

  readonly #onDismiss = (): void => {
    const hadKeyboard = this.#hasKeyboard() || nobodyHasKeyboard(this.#note.ownerDocument);
    this.hide();
    if (hadKeyboard) this.#options.restoreFocus();
  };

  readonly #onKeyDown = (e: KeyboardEvent): void => {
    if (e.defaultPrevented || usedByInputMethod(e)) return;
    if (this.visible && e.key === 'Escape' && !e.ctrlKey && !e.altKey && !e.metaKey && !e.shiftKey) {
      e.preventDefault();
      this.#onDismiss();
    } else if (typesText(e) && !takesText(e.target) && !this.#hasKeyboard() && this.#options.applies()) {
      this.#show();
    }
  };
}
