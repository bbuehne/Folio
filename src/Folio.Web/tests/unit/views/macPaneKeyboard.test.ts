// @vitest-environment happy-dom
// Escape and Shift+Tab in the rendered view of the Mac app (folio-kgc.53).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { keepPaneKeyboard } from '../../../src/views/macPaneKeyboard';
import { TypingNote } from '../../../src/views/typingNote';

let pane: HTMLElement;
let link: HTMLAnchorElement;
let stop: () => void;

const press = (type: 'keydown' | 'keyup', target: EventTarget, init: KeyboardEventInit): KeyboardEvent => {
  const e = new KeyboardEvent(type, { bubbles: true, cancelable: true, ...init });
  target.dispatchEvent(e);
  return e;
};

beforeEach(() => {
  document.body.replaceChildren();
  pane = document.body.appendChild(document.createElement('div'));
  pane.tabIndex = 0;
  link = pane.appendChild(document.createElement('a'));
  link.href = '#x';
  stop = keepPaneKeyboard(pane);
});

afterEach(() => {
  stop();
});

describe('Escape', () => {
  it('is marked as used in the pane and on what is in it', () => {
    expect(press('keydown', pane, { key: 'Escape' }).defaultPrevented).toBe(true);
    expect(press('keydown', link, { key: 'Escape' }).defaultPrevented).toBe(true);
  });

  it('is left alone outside the pane, with a modifier, for an input method, and so is every other key', () => {
    expect(press('keydown', document.body, { key: 'Escape' }).defaultPrevented).toBe(false);
    expect(press('keydown', pane, { key: 'Escape', metaKey: true }).defaultPrevented).toBe(false);
    expect(press('keydown', pane, { key: 'Escape', isComposing: true }).defaultPrevented).toBe(false);
    expect(press('keydown', pane, { key: 'ArrowDown' }).defaultPrevented).toBe(false);
  });

  it('still reaches a listener of the page as an unused key', () => {
    const seen = vi.fn((e: Event) => e.defaultPrevented);
    pane.addEventListener('keydown', seen);
    press('keydown', pane, { key: 'Escape' });
    expect(seen).toHaveReturnedWith(false);
  });

  it('hides the note first, which was there before', () => {
    stop();
    const note = new TypingNote({ host: document.body, applies: () => true, goToRaw: vi.fn(), focusEditor: vi.fn(), restoreFocus: vi.fn() });
    stop = keepPaneKeyboard(pane);
    press('keydown', pane, { key: 'a' });
    expect(note.visible).toBe(true);
    press('keydown', pane, { key: 'Escape' });
    expect(note.visible).toBe(false);
    note.dispose();
  });
});

describe('Shift+Tab', () => {
  it.each([false, true])('gives the pane the focus anew when it stayed there (Option: %s)', (altKey) => {
    pane.focus();
    const focused = vi.fn();
    pane.addEventListener('focus', focused);
    press('keyup', pane, { key: 'Tab', shiftKey: true, altKey });
    expect(focused).toHaveBeenCalledTimes(1);
    expect(document.activeElement).toBe(pane);
  });

  it('does nothing when the focus went elsewhere, nor for Tab alone', () => {
    const focused = vi.fn();
    link.focus();
    pane.addEventListener('focus', focused);
    press('keyup', link, { key: 'Tab', shiftKey: true });
    expect(document.activeElement).toBe(link);
    pane.focus();
    focused.mockClear();
    press('keyup', pane, { key: 'Tab' });
    expect(focused).not.toHaveBeenCalled();
  });
});
