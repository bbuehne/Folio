import { afterEach, describe, expect, it, vi } from 'vitest';
import { buildShortcutTable, chordOf, clampZoom, HOLD_TYPING_MS, installKeyboardRouter, normalizeChord, sameZoom, stepZoom, ZOOM_STEPS, zoomKeyOf, type ZoomKey } from '../../../src/editor/keyboard';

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

  it('on a Mac Command is Ctrl and Control comes last as Win', () => {
    expect(chordOf(key('KeyS', { metaKey: true }), true)).toBe('Ctrl+KeyS');
    expect(chordOf(key('KeyH', { metaKey: true, ctrlKey: true }), true)).toBe('Ctrl+Win+KeyH');
    expect(chordOf(key('Tab', { ctrlKey: true, shiftKey: true }), true)).toBe('Shift+Win+Tab');
    expect(chordOf(key('MetaLeft', { metaKey: true }), true)).toBeUndefined();
    expect(normalizeChord('win+ctrl+KeyH')).toBe('Ctrl+Win+KeyH');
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

  // ADR 0734 replaced the 0.1 steps of ADR 0123 with Chromium's preset steps, the steps the isolated HTML view's own
  // Ctrl+wheel zoom takes, so every view of a tab zooms alike; 300% is seven steps from 100% instead of twenty.
  it('steps through the preset steps within the settings range', () => {
    let z = 1;
    for (let i = 0; i < 3; i++) z = stepZoom(z, 'in');
    expect(z).toBe(1.5);
    for (let i = 0; i < 4; i++) z = stepZoom(z, 'in');
    expect(z).toBe(3);
    expect(stepZoom(1, 'out')).toBe(0.9);
    expect(stepZoom(1.3, 'in')).toBe(1.5);
    expect(stepZoom(1.3, 'out')).toBe(1.25);
    expect(stepZoom(1 / 3, 'in')).toBe(0.5);
    expect(stepZoom(5, 'in')).toBe(5);
    expect(stepZoom(0.25, 'out')).toBe(0.25);
    expect(clampZoom(Number.NaN)).toBe(1);
    expect(clampZoom(100)).toBe(5);
  });

  it('resets to the default zoom, which is 1 unless given', () => {
    expect(stepZoom(2.7, 'reset')).toBe(1);
    expect(stepZoom(2.7, 'reset', 1.5)).toBe(1.5);
    expect(stepZoom(1, 'reset', 9)).toBe(5);
  });

  it('has the same steps as Core (ZoomLevels.Steps)', () => {
    expect(ZOOM_STEPS).toEqual([0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5]);
  });

  it('compares zooms to two decimals', () => {
    expect(sameZoom(1.5, 1.504)).toBe(true);
    expect(sameZoom(1.5, 1.51)).toBe(false);
  });
});

describe('installKeyboardRouter', () => {
  let dispose: (() => void) | undefined;

  afterEach(() => {
    dispose?.();
    dispose = undefined;
  });

  function install(mac = false): { commands: string[]; ahead: string[]; zooms: ZoomKey[]; setShortcuts: (s: { chord: string; commandId: string; holdTyping?: boolean }[]) => void } {
    const commands: string[] = [];
    const ahead: string[] = [];
    const zooms: ZoomKey[] = [];
    const router = installKeyboardRouter(window, { onCommand: (c) => commands.push(c), onTypedAhead: (c, text) => ahead.push(`${c} ${text}`), onZoom: (z) => zooms.push(z), mac });
    dispose = () => {
      router.dispose();
    };
    return { commands, ahead, zooms, setShortcuts: (s) => {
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

  it('takes Ctrl+Shift+V from the editor, so it never pastes as plain text (view.cycle, ADR 0170)', () => {
    const { commands, setShortcuts } = install();
    setShortcuts([{ chord: 'Ctrl+Shift+KeyV', commandId: 'view.cycle' }]);
    const { event, reachedTarget } = press('KeyV', { ctrlKey: true, shiftKey: true });
    expect(commands).toEqual(['view.cycle']);
    expect(event.defaultPrevented).toBe(true);
    expect(reachedTarget).toBe(false);
  });

  describe('typing behind a command that takes the keyboard away (ADR 0887)', () => {
    const table = [
      { chord: 'Ctrl+KeyN', commandId: 'file.new', holdTyping: true },
      { chord: 'Ctrl+KeyS', commandId: 'file.save' },
    ];

    afterEach(() => {
      vi.restoreAllMocks();
    });

    it('goes to the host key by key, and not into the document', () => {
      const { ahead, setShortcuts } = install();
      setShortcuts(table);
      press('KeyN', { ctrlKey: true, key: 'n' });
      const { event, reachedTarget } = press('KeyA', { key: 'a' });
      expect(event.defaultPrevented).toBe(true);
      expect(reachedTarget).toBe(false);
      press('KeyB', { key: 'B', shiftKey: true });
      press('', { key: 'c' }); // an on-screen keyboard names no physical key
      press('Enter', { key: 'Enter' });
      press('Tab', { key: 'Tab' });
      press('Backspace', { key: 'Backspace' });
      expect(ahead).toEqual(['file.new a', 'file.new B', 'file.new c', 'file.new \n', 'file.new \t', 'file.new \b']);
    });

    it('takes AltGr characters, and keeps dead keys and Delete from the document', () => {
      const { ahead, setShortcuts } = install();
      setShortcuts(table);
      press('KeyN', { ctrlKey: true, key: 'n' });
      press('KeyQ', { key: '@', ctrlKey: true, altKey: true, modifierAltGraph: true });
      expect(press('BracketRight', { key: 'Dead' }).reachedTarget).toBe(false);
      expect(press('Delete', { key: 'Delete' }).reachedTarget).toBe(false);
      expect(ahead).toEqual(['file.new @']);
    });

    it('leaves other shortcuts and keys that type nothing alone', () => {
      const { ahead, commands, setShortcuts } = install();
      setShortcuts(table);
      press('KeyN', { ctrlKey: true, key: 'n' });
      press('KeyS', { ctrlKey: true, key: 's' });
      expect(press('ArrowLeft', { key: 'ArrowLeft' }).reachedTarget).toBe(true);
      expect(commands).toEqual(['file.new', 'file.save']);
      expect(ahead).toEqual([]);
    });

    it('goes on for a key that arrives after the page lost the keyboard, and ends when the page has it again, or after a second', () => {
      const { ahead, setShortcuts } = install();
      setShortcuts(table);
      press('KeyN', { ctrlKey: true, key: 'n' });
      window.dispatchEvent(new FocusEvent('blur'));
      press('KeyZ', { key: 'z' });
      window.dispatchEvent(new FocusEvent('focus'));
      expect(press('KeyA', { key: 'a' }).reachedTarget).toBe(true);
      expect(ahead.splice(0)).toEqual(['file.new z']);

      const pressed = vi.spyOn(Event.prototype, 'timeStamp', 'get').mockReturnValue(5000);
      press('KeyN', { ctrlKey: true, key: 'n' });
      pressed.mockReturnValue(5000 + HOLD_TYPING_MS);
      expect(press('KeyA', { key: 'a' }).reachedTarget).toBe(true);
      expect(ahead).toEqual([]);
    });

    it('counts from when a key was pressed, not from when a page that stood still gets to it (folio-id3t)', () => {
      const { ahead, setShortcuts } = install();
      setShortcuts(table);
      const now = vi.spyOn(performance, 'now').mockReturnValue(5000);
      const pressed = vi.spyOn(Event.prototype, 'timeStamp', 'get').mockReturnValue(5000);
      press('KeyN', { ctrlKey: true, key: 'n' });
      now.mockReturnValue(23000);
      pressed.mockReturnValue(5120);
      expect(press('KeyA', { key: 'a' }).reachedTarget).toBe(false);
      expect(ahead).toEqual(['file.new a']);
    });

    it('does not start without the host asking for it', () => {
      const { ahead, setShortcuts } = install();
      setShortcuts([{ chord: 'Ctrl+KeyN', commandId: 'file.new' }]);
      press('KeyN', { ctrlKey: true, key: 'n' });
      expect(press('KeyA', { key: 'a' }).reachedTarget).toBe(true);
      expect(ahead).toEqual([]);
    });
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

  it('a new table replaces the old one: the old chord is the editor\'s again (ADR 0866)', () => {
    const { commands, setShortcuts } = install();
    setShortcuts([{ chord: 'Ctrl+KeyS', commandId: 'file.save' }, { chord: 'Ctrl+KeyO', commandId: 'file.open' }]);
    setShortcuts([{ chord: 'Ctrl+Alt+KeyK', commandId: 'file.save' }]);
    expect(press('KeyS', { ctrlKey: true })).toMatchObject({ reachedTarget: true, event: { defaultPrevented: false } });
    expect(press('KeyO', { ctrlKey: true }).reachedTarget).toBe(true);
    expect(press('KeyK', { ctrlKey: true, altKey: true }).reachedTarget).toBe(false);
    expect(commands).toEqual(['file.save']);
  });

  it('on a Mac forwards and zooms with Command, and leaves Control to the editor (ADR 0871)', () => {
    const { commands, zooms, setShortcuts } = install(true);
    setShortcuts([{ chord: 'Ctrl+KeyS', commandId: 'file.save' }, { chord: 'Win+Tab', commandId: 'tab.next' }]);
    expect(press('KeyS', { metaKey: true }).reachedTarget).toBe(false);
    expect(press('Tab', { ctrlKey: true }).reachedTarget).toBe(false);
    expect(press('KeyS', { ctrlKey: true }).reachedTarget).toBe(true);
    expect(press('Equal', { metaKey: true }).reachedTarget).toBe(false);
    expect(press('Digit0', { ctrlKey: true }).reachedTarget).toBe(true);
    expect(commands).toEqual(['file.save', 'tab.next']);
    expect(zooms).toEqual(['in']);
  });

  it('leaves a zoom key without a command id to the editor (ADR 0866)', () => {
    const { commands, zooms, setShortcuts } = install();
    setShortcuts([{ chord: 'Ctrl+Digit0', commandId: '' }]);
    expect(press('Digit0', { ctrlKey: true }).reachedTarget).toBe(true);
    expect(press('Minus', { ctrlKey: true }).reachedTarget).toBe(false);
    expect(commands).toEqual([]);
    expect(zooms).toEqual(['out']);
  });
});
