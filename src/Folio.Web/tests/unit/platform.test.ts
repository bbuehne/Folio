import { describe, expect, it } from 'vitest';
import { hasCtrl, hasWin, shownKeys } from '../../src/platform';

describe('the keys of a Mac (ADR 0871)', () => {
  it('Command takes the place of Ctrl, and Control is the fourth modifier', () => {
    const command = { ctrlKey: false, metaKey: true };
    const control = { ctrlKey: true, metaKey: false };
    expect([hasCtrl(command, true), hasWin(command, true)]).toEqual([true, false]);
    expect([hasCtrl(control, true), hasWin(control, true)]).toEqual([false, true]);
    expect([hasCtrl(command, false), hasWin(command, false)]).toEqual([false, true]);
    expect([hasCtrl(control, false), hasWin(control, false)]).toEqual([true, false]);
  });

  it('shows shortcuts with the symbols of the menus', () => {
    expect(shownKeys('Ctrl+C', true)).toBe('⌘C');
    expect(shownKeys('Alt+Shift+Enter', true)).toBe('⌥⇧Return');
    expect(shownKeys('Ctrl+Win+O', true)).toBe('⌃⌘O');
    expect(shownKeys('Alt+Shift+Enter', false)).toBe('Alt+Shift+Enter');
  });
});
