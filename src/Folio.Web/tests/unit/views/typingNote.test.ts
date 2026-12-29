// @vitest-environment happy-dom
// The note for typing in the rendered view (folio-u9nm, ADR 0908): when it shows and how long it stays.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { TYPING_NOTE_VISIBLE_MS, TypingNote } from '../../../src/views/typingNote';

let host: HTMLElement;
let note: TypingNote;
let applies = true;
const goToRaw = vi.fn();
const focusEditor = vi.fn();
const restoreFocus = vi.fn();

const press = (key: string, init: KeyboardEventInit = {}, target: HTMLElement = host): KeyboardEvent => {
  const e = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
  target.dispatchEvent(e);
  return e;
};
const button = (name: string): HTMLButtonElement => host.querySelector(`[data-folio-typingnote="${name}"]`) as HTMLButtonElement;

beforeEach(() => {
  vi.useFakeTimers();
  vi.clearAllMocks();
  applies = true;
  document.body.replaceChildren();
  host = document.body.appendChild(document.createElement('div'));
  note = new TypingNote({ host, applies: () => applies, goToRaw, focusEditor, restoreFocus });
});

afterEach(() => {
  note.dispose();
  vi.useRealTimers();
});

describe('TypingNote', () => {
  it.each(['a', 'É', '7', '?', '\u{1F643}'])('shows for the character %s and leaves the key alone', (key) => {
    expect(press(key).defaultPrevented).toBe(false);
    expect(note.visible).toBe(true);
  });

  it.each([' ', 'Enter', 'Tab', 'Backspace', 'Delete', 'Dead', 'ArrowUp', 'F5'])('stays away for the key "%s"', (key) => {
    press(key);
    expect(note.visible).toBe(false);
  });

  it('stays away for shortcuts, an input method, a key already used, and where it does not apply', () => {
    press('a', { ctrlKey: true });
    press('a', { metaKey: true });
    // happy-dom reports AltGraph for every key with Alt; a browser only for AltGr, which types.
    const alt = new KeyboardEvent('keydown', { key: 'a', altKey: true, bubbles: true });
    alt.getModifierState = (key) => key === 'Alt';
    host.dispatchEvent(alt);
    press('a', { isComposing: true });
    const used = new KeyboardEvent('keydown', { key: 'a', cancelable: true });
    used.preventDefault();
    window.dispatchEvent(used);
    applies = false;
    press('a');
    expect(note.visible).toBe(false);
  });

  it('stays away while someone types in a box', () => {
    press('a', {}, host.appendChild(document.createElement('input')));
    press('a', {}, host.appendChild(document.createElement('textarea')));
    expect(note.visible).toBe(false);
  });

  it('goes after a while without typing, and more typing keeps it', () => {
    press('a');
    vi.advanceTimersByTime(TYPING_NOTE_VISIBLE_MS - 1);
    press('b');
    vi.advanceTimersByTime(TYPING_NOTE_VISIBLE_MS - 1);
    expect(note.visible).toBe(true);
    vi.advanceTimersByTime(1);
    expect(note.visible).toBe(false);
  });

  it('stays while the keyboard is on it', () => {
    press('a');
    button('raw').focus();
    vi.advanceTimersByTime(TYPING_NOTE_VISIBLE_MS * 2);
    expect(note.visible).toBe(true);
    button('dismiss').click();
    expect(note.visible).toBe(false);
    expect(restoreFocus).toHaveBeenCalledOnce();
  });

  it('gives the keyboard back when nobody has it, and never takes it from something else', () => {
    press('a');
    button('dismiss').click();
    expect(restoreFocus).toHaveBeenCalledOnce();
    press('a');
    host.appendChild(document.createElement('input')).focus();
    button('dismiss').click();
    expect(restoreFocus).toHaveBeenCalledOnce();
  });

  it('gives the editor the keyboard only when its button asked for Raw', () => {
    press('a');
    note.viewChanged('raw');
    expect(focusEditor).not.toHaveBeenCalled();
    note.viewChanged('rendered');
    press('a');
    button('raw').click();
    expect(goToRaw).toHaveBeenCalledOnce();
    note.viewChanged('raw');
    expect(note.visible).toBe(false);
    expect(focusEditor).toHaveBeenCalledOnce();
    note.viewChanged('raw');
    expect(focusEditor).toHaveBeenCalledOnce();
  });
});
