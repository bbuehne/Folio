import { afterEach, describe, expect, it } from 'vitest';
import { buildShortcutTable, chordOf, clampZoom, installKeyboardRouter, normalizeChord, stepZoom, zoomKeyOf, type ZoomKey } from '../../../src/editor/keyboard';

const key = (code: string, mods: Partial<{ ctrlKey: boolean; altKey: boolean; shiftKey: boolean; metaKey: boolean }> = {}) => ({
  code,
  ctrlKey: false,
  altKey: false,
  shiftKey: false,
  metaKey: false,
  ...mods,
});

describe('chords', () => {
  it('builds [Ctrl+][Alt+][Shift+]code in a fixed order', () => {
    expect(chordOf(key('KeyS', { ctrlKey: true }))).toBe('Ctrl+KeyS');
    expect(chordOf(key('KeyP', { ctrlKey: true, shiftKey: true, altKey: true }))).toBe('Ctrl+Alt+Shift+KeyP');
    expect(chordOf(key('F5'))).toBe('F5');
  });

  it('ignores bare modifiers, IME events and Windows-key chords', () => {
    expect(chordOf(key('ControlLeft', { ctrlKey: true }))).toBeUndefined();
    expect(chordOf(key(''))).toBeUndefined();
    expect(chordOf(key('KeyE', { metaKey: true }))).toBeUndefined();
  });

  it('normalizes host chords and drops malformed ones', () => {
    expect(normalizeChord('shift+ctrl+KeyP')).toBe('Ctrl+Shift+KeyP');
    expect(normalizeChord('Ctrl+')).toBeUndefined();
    expect(normalizeChord('Cmd+KeyS')).toBeUndefined();
    const table = buildShortcutTable([
      { chord: 'Ctrl+KeyS', commandId: 'file.save' },
      { chord: 'ctrl+shift+KeyP', commandId: 'app.palette' },
      { chord: 'Ctrl+KeyS', commandId: 'file.saveOverride' },
      { chord: 'Hyper+KeyX', commandId: 'nope' },
    ]);
    expect([...table]).toEqual([
      ['Ctrl+KeyS', 'file.saveOverride'],
      ['Ctrl+Shift+KeyP', 'app.palette'],
    ]);
  });
});

describe('zoom', () => {
  it('recognizes the zoom keys', () => {
    expect(zoomKeyOf('Ctrl+Equal')).toBe('in');
    expect(zoomKeyOf('Ctrl+NumpadAdd')).toBe('in');
    expect(zoomKeyOf('Ctrl+Minus')).toBe('out');
    expect(zoomKeyOf('Ctrl+Digit0')).toBe('reset');
    expect(zoomKeyOf('Ctrl+KeyZ')).toBeUndefined();
  });

  it('steps by 0.1 within the settings range without drifting', () => {
    let z = 1;
    for (let i = 0; i < 3; i++) z = stepZoom(z, 'in');
    expect(z).toBe(1.3);
    expect(stepZoom(5, 'in')).toBe(5);
    expect(stepZoom(0.25, 'out')).toBe(0.25);
    expect(stepZoom(2.7, 'reset')).toBe(1);
    expect(clampZoom(Number.NaN)).toBe(1);
    expect(clampZoom(100)).toBe(5);
  });
});

describe('installKeyboardRouter', () => {
  let dispose: (() => void) | undefined;

  afterEach(() => {
    dispose?.();
    dispose = undefined;
  });

  function install(): { commands: string[]; zooms: ZoomKey[]; setShortcuts: (s: { chord: string; commandId: string }[]) => void } {
    const commands: string[] = [];
    const zooms: ZoomKey[] = [];
    const router = installKeyboardRouter(window, { onCommand: (c) => commands.push(c), onZoom: (z) => zooms.push(z) });
    dispose = () => {
      router.dispose();
    };
    return { commands, zooms, setShortcuts: (s) => {
        router.setShortcuts(s);
      },
    };
  }

  function press(code: string, mods: Partial<KeyboardEventInit> = {}): { event: KeyboardEvent; reachedTarget: boolean } {
    const target = document.createElement('textarea');
    document.body.append(target);
    let reachedTarget = false;
    target.addEventListener('keydown', () => {
      reachedTarget = true;
    });
    const event = new KeyboardEvent('keydown', { code, bubbles: true, cancelable: true, ...mods });
    target.dispatchEvent(event);
    target.remove();
    return { event, reachedTarget };
  }

  it('forwards listed chords as commands before the editor sees them', () => {
    const { commands, setShortcuts } = install();
    setShortcuts([{ chord: 'Ctrl+KeyS', commandId: 'file.save' }]);
    const { event, reachedTarget } = press('KeyS', { ctrlKey: true });
    expect(commands).toEqual(['file.save']);
    expect(event.defaultPrevented).toBe(true);
    expect(reachedTarget).toBe(false);
  });

  it('takes Ctrl+Shift+V from the editor, so it never pastes as plain text (view.cycle, ADR 0201)', () => {
    const { commands, setShortcuts } = install();
    setShortcuts([{ chord: 'Ctrl+Shift+KeyV', commandId: 'view.cycle' }]);
    const { event, reachedTarget } = press('KeyV', { ctrlKey: true, shiftKey: true });
    expect(commands).toEqual(['view.cycle']);
    expect(event.defaultPrevented).toBe(true);
    expect(reachedTarget).toBe(false);
  });

  it('lets editing keys through to the editor', () => {
    const { commands, zooms, setShortcuts } = install();
    setShortcuts([{ chord: 'Ctrl+KeyS', commandId: 'file.save' }]);
    const { event, reachedTarget } = press('KeyF', { ctrlKey: true });
    expect(reachedTarget).toBe(true);
    expect(event.defaultPrevented).toBe(false);
    expect(commands).toEqual([]);
    expect(zooms).toEqual([]);
  });

  it('handles Ctrl+0 and Ctrl+wheel as view zoom, unless the host forwards the chord', () => {
    const { commands, zooms, setShortcuts } = install();
    expect(press('Digit0', { ctrlKey: true }).reachedTarget).toBe(false);
    const wheel = new WheelEvent('wheel', { deltaY: -100, ctrlKey: true, cancelable: true, bubbles: true });
    // happy-dom 21.0.4's WheelEvent drops ctrlKey from its init dict (Playwright covers the real one).
    Object.defineProperty(wheel, 'ctrlKey', { value: true });
    document.body.dispatchEvent(wheel);
    expect(wheel.defaultPrevented).toBe(true);
    document.body.dispatchEvent(new WheelEvent('wheel', { deltaY: 100, cancelable: true, bubbles: true }));
    expect(zooms).toEqual(['reset', 'in']);

    setShortcuts([{ chord: 'Ctrl+Digit0', commandId: 'view.resetZoom' }]);
    press('Digit0', { ctrlKey: true });
    expect(commands).toEqual(['view.resetZoom']);
    expect(zooms).toEqual(['reset', 'in']);
  });
});
