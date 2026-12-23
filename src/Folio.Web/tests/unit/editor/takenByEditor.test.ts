import { afterEach, describe, expect, it } from 'vitest';
import { takenByEditor } from '../../../src/editor/takenByEditor';

/** Presses a key in `target`, prevented there or not, and answers what a listener on the pane is told. */
function press(html: string, selector: string, key: string, prevent: boolean): boolean {
  document.body.innerHTML = `<div id="pane">${html}</div>`;
  const target = document.querySelector(selector) as HTMLElement;
  if (prevent) target.addEventListener('keydown', (e) => { e.preventDefault(); });
  let taken: boolean | undefined;
  document.getElementById('pane')?.addEventListener('keydown', (e) => { taken = takenByEditor(e); });
  target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
  if (taken === undefined) throw new Error('the key press did not reach the pane');
  return taken;
}

const EDITOR = '<div class="monaco-editor"><textarea class="inputarea"></textarea></div>';

describe('takenByEditor', () => {
  afterEach(() => { document.body.innerHTML = ''; });

  it('a key nobody used is free', () => {
    expect(press(EDITOR, 'textarea', 'Escape', false)).toBe(false);
  });

  it("Escape prevented by Monaco's textarea is still free (WebKit)", () => {
    expect(press(EDITOR, 'textarea', 'Escape', true)).toBe(false);
  });

  it('another key prevented there is taken', () => {
    expect(press(EDITOR, 'textarea', 'F8', true)).toBe(true);
  });

  it('Escape prevented anywhere else is taken', () => {
    expect(press('<textarea></textarea>', 'textarea', 'Escape', true)).toBe(true);
    expect(press('<div class="monaco-editor"><input></div>', 'input', 'Escape', true)).toBe(true);
  });
});
