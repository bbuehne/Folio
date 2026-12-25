/**
 * The find bar and an input method (folio-kgc.1): a key the input method used to accept or drop a word is not the bar's. WebKit
 * can send such a key with `isComposing` false and only the key code 229.
 */
/* eslint-disable @typescript-eslint/no-deprecated -- the key code is what these tests are about */
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { PreviewFindBar } from '../../../src/find/findBar';

let bar: PreviewFindBar;
let input: HTMLInputElement;

beforeEach(() => {
  const root = document.createElement('div');
  root.innerHTML = '<p>日本語 and 日本語 and 日本語</p>';
  document.body.append(root);
  bar = new PreviewFindBar({ root });
  bar.show('日本語');
  const box = bar.element.querySelector('input');
  if (box === null) throw new Error('no text box');
  input = box;
});

afterEach(() => {
  bar.dispose();
  document.body.replaceChildren();
});

function press(key: string, init: KeyboardEventInit): KeyboardEvent {
  const e = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
  input.dispatchEvent(e);
  return e;
}

const count = (): string | null | undefined => bar.element.querySelector('.folio-find-count')?.textContent;

const usedKeys: [string, KeyboardEventInit][] = [
  ['still composing', { isComposing: true, keyCode: 229 }],
  ['already finished (WebKit)', { isComposing: false, keyCode: 229 }],
];

describe('PreviewFindBar and an input method', () => {
  it('moves with Enter and closes with Escape when no input method used the key', () => {
    expect(count()).toBe('1 of 3');
    expect(press('Enter', { keyCode: 13 }).defaultPrevented).toBe(true);
    expect(count()).toBe('2 of 3');
    expect(press('Escape', { keyCode: 27 }).defaultPrevented).toBe(true);
    expect(bar.open).toBe(false);
  });

  it.each(usedKeys)('stays on the match when Enter accepted a word, %s', (_name, init) => {
    expect(press('Enter', init).defaultPrevented).toBe(false);
    expect(count()).toBe('1 of 3');
  });

  it.each(usedKeys)('stays open when Escape dropped a word, %s', (_name, init) => {
    expect(press('Escape', init).defaultPrevented).toBe(false);
    expect(bar.open).toBe(true);
  });
});
