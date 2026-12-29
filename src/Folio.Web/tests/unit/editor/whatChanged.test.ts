// @vitest-environment happy-dom
// The "What changed" bar (folio-e33.7, ADR 0352, 0356): lifetime and behaviour, without Monaco.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ReloadInfo } from '../../../src/editor/session';
import { WHAT_CHANGED_VISIBLE_MS, WhatChanged } from '../../../src/editor/whatChanged';

const info = (n = 1): ReloadInfo => ({ docId: 'd1', version: n, previousText: `before ${String(n)}`, lineRanges: [{ start: 1, end: 1 }] });

interface Setup {
  host: HTMLElement;
  bar: WhatChanged;
  opened: [string, string][];
  focusRestored: number;
}

function setup(openDiff?: (docId: string, text: string) => void): Setup {
  document.body.replaceChildren();
  const host = document.createElement('div');
  const editor = document.createElement('div');
  host.append(editor);
  document.body.append(host);
  const state: Setup = { host, opened: [], focusRestored: 0 } as unknown as Setup;
  state.bar = new WhatChanged({
    host,
    openDiff:
      openDiff ??
      ((docId, text) => {
        state.opened.push([docId, text]);
      }),
    restoreFocus: () => {
      state.focusRestored++;
    },
  });
  return state;
}

const element = (host: HTMLElement): HTMLElement => host.querySelector('.folio-whatchanged') as HTMLElement;
const button = (host: HTMLElement, which: 'open' | 'dismiss'): HTMLButtonElement => host.querySelector(`[data-folio-whatchanged="${which}"]`) as HTMLButtonElement;

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('WhatChanged', () => {
  it('is added hidden, first in the page, with two real buttons', () => {
    const { host } = setup();
    expect(host.firstElementChild).toBe(element(host));
    expect(element(host).hidden).toBe(true);
    expect(button(host, 'open').tagName).toBe('BUTTON');
    expect(button(host, 'open').textContent).toBe('What changed');
    expect(button(host, 'dismiss').tagName).toBe('BUTTON');
  });

  it('takes the keyboard on its What changed button only while shown (region cycling, ADR 0821)', () => {
    const { host, bar } = setup();
    expect(bar.element).toBe(element(host));
    expect(bar.focus()).toBe(false);
    bar.reloaded(info(1));
    expect(bar.focus()).toBe(true);
    expect(document.activeElement).toBe(button(host, 'open'));
  });

  it('shows with a status text after a reload and offers the text before the reload to the diff, then hides', () => {
    const { host, bar, opened } = setup();
    bar.reloaded(info(2));
    expect(element(host).hidden).toBe(false);
    expect(element(host).querySelector('[role="status"]')?.textContent).toBe('File reloaded from disk.');
    button(host, 'open').click();
    expect(opened).toEqual([['d1', 'before 2']]);
    expect(element(host).hidden).toBe(true);
    expect(bar.visible).toBe(false);
  });

  it('a newer reload replaces the older one (the diff is of the latest reload)', () => {
    const { host, bar, opened } = setup();
    bar.reloaded(info(1));
    bar.reloaded(info(2));
    button(host, 'open').click();
    expect(opened).toEqual([['d1', 'before 2']]);
  });

  it('hides on dismiss, on an edit and when the document closes, and drops what it held', () => {
    const { host, bar, opened } = setup();
    bar.reloaded(info());
    button(host, 'dismiss').click();
    expect(element(host).hidden).toBe(true);
    button(host, 'open').click(); // nothing to open any more
    expect(opened).toEqual([]);
    bar.reloaded(info());
    bar.edited();
    expect(element(host).hidden).toBe(true);
    bar.reloaded(info());
    bar.closed();
    expect(element(host).hidden).toBe(true);
  });

  it('hides by itself after the visible time', () => {
    const { host, bar } = setup();
    bar.reloaded(info());
    vi.advanceTimersByTime(WHAT_CHANGED_VISIBLE_MS - 1);
    expect(element(host).hidden).toBe(false);
    vi.advanceTimersByTime(2);
    expect(element(host).hidden).toBe(true);
  });

  it('a newer reload restarts the timer', () => {
    const { host, bar } = setup();
    bar.reloaded(info(1));
    vi.advanceTimersByTime(WHAT_CHANGED_VISIBLE_MS - 1000);
    bar.reloaded(info(2));
    vi.advanceTimersByTime(WHAT_CHANGED_VISIBLE_MS - 1000);
    expect(element(host).hidden).toBe(false);
    vi.advanceTimersByTime(1500);
    expect(element(host).hidden).toBe(true);
  });

  it('stays while the pointer is on it or focus is inside it, and goes once they leave', () => {
    const { host, bar } = setup();
    bar.reloaded(info());
    element(host).dispatchEvent(new MouseEvent('mouseenter'));
    vi.advanceTimersByTime(WHAT_CHANGED_VISIBLE_MS * 2);
    expect(element(host).hidden).toBe(false);
    element(host).dispatchEvent(new MouseEvent('mouseleave'));
    vi.advanceTimersByTime(WHAT_CHANGED_VISIBLE_MS + 1);
    expect(element(host).hidden).toBe(true);

    bar.reloaded(info());
    button(host, 'open').focus();
    vi.advanceTimersByTime(WHAT_CHANGED_VISIBLE_MS * 2);
    expect(element(host).hidden).toBe(false);
    button(host, 'open').blur();
    vi.advanceTimersByTime(WHAT_CHANGED_VISIBLE_MS + 1);
    expect(element(host).hidden).toBe(true);
  });

  it('Escape in the bar dismisses it and gives focus back; Dismiss does too, but never takes it from something else', () => {
    const state = setup();
    const { host, bar } = state;
    bar.reloaded(info());
    button(host, 'open').focus();
    button(host, 'open').dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    expect(element(host).hidden).toBe(true);
    expect(state.focusRestored).toBe(1);

    const other = document.body.appendChild(document.createElement('input'));
    other.focus();
    bar.reloaded(info());
    button(host, 'dismiss').click(); // a click with the focus somewhere else in the page (programmatic)
    expect(state.focusRestored).toBe(1);
    expect(document.activeElement).toBe(other);

    other.remove(); // nobody has it: the state a click leaves behind in the Mac's web view
    bar.reloaded(info());
    button(host, 'dismiss').click();
    expect(state.focusRestored).toBe(2);
  });

  it('survives a diff that cannot open: it hides and reports to the console', () => {
    const errors = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    const { host, bar } = setup(() => {
      throw new Error('gone');
    });
    bar.reloaded(info());
    button(host, 'open').click();
    expect(element(host).hidden).toBe(true);
    expect(errors).toHaveBeenCalledTimes(1);
    errors.mockRestore();
  });

  it('dispose removes the bar', () => {
    const { host, bar } = setup();
    bar.dispose();
    expect(host.querySelector('.folio-whatchanged')).toBeNull();
  });
});
