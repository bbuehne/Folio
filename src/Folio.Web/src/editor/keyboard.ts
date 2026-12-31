/**
 * Keyboard routing in front of Monaco (ADR 0025, ADR 0123).
 *
 * A capture-phase `keydown` listener on the window sees every key before Monaco's textarea does.
 * Chords the host listed in `bridge.hello` or `shortcuts.changed` `forwardedShortcuts` are swallowed and sent as
 * `command.invoke`; the page's own view zoom keys (Ctrl+=, Ctrl+-, Ctrl+0, SPEC 5.2) come next;
 * everything else reaches Monaco unchanged. The forwarded table wins over both, so the host can
 * take any key, including zoom; an entry without a command id gives a zoom key back to the editor (ADR 0866).
 * What is typed behind a chord whose command takes the keyboard elsewhere goes to the host, not into this document (ADR 0887).
 */
import type { ForwardedShortcut } from '../bridge/protocol';
import { hasCtrl, hasWin, isMac } from '../platform';

/** The `KeyboardEvent` fields a chord is built from. */
export interface KeyLike {
  readonly code: string;
  readonly ctrlKey: boolean;
  readonly altKey: boolean;
  readonly shiftKey: boolean;
  readonly metaKey: boolean;
}

const MODIFIER_CODES = new Set([
  'ControlLeft',
  'ControlRight',
  'AltLeft',
  'AltRight',
  'ShiftLeft',
  'ShiftRight',
  'MetaLeft',
  'MetaRight',
]);

/**
 * The chord of a key event in the `ForwardedShortcut.chord` format:
 * `[Ctrl+][Alt+][Shift+]<KeyboardEvent.code>`. Undefined for a bare modifier, an empty code (IME)
 * or a Windows-key chord (the OS owns those). On a Mac `Ctrl+` is Command, and Control is `Win+` after the other
 * modifiers (ADR 0871).
 */
export function chordOf(e: KeyLike, mac: boolean = isMac): string | undefined {
  if (e.code === '' || MODIFIER_CODES.has(e.code) || (!mac && e.metaKey)) return undefined;
  return `${hasCtrl(e, mac) ? 'Ctrl+' : ''}${e.altKey ? 'Alt+' : ''}${e.shiftKey ? 'Shift+' : ''}${mac && hasWin(e, mac) ? 'Win+' : ''}${e.code}`;
}

/** Normalizes a chord from the host: modifier order and case do not matter, the code does. */
export function normalizeChord(chord: string): string | undefined {
  const parts = chord.split('+').map((p) => p.trim());
  const code = parts.pop();
  if (code === undefined || code === '') return undefined;
  const mods = new Set(parts.map((p) => p.toLowerCase()));
  for (const m of mods) if (m !== 'ctrl' && m !== 'alt' && m !== 'shift' && m !== 'win') return undefined;
  return `${mods.has('ctrl') ? 'Ctrl+' : ''}${mods.has('alt') ? 'Alt+' : ''}${mods.has('shift') ? 'Shift+' : ''}${mods.has('win') ? 'Win+' : ''}${code}`;
}

/** Chord to command id; later entries for the same chord win. An empty id means the editor has the chord, not the page's zoom keys. */
export function buildShortcutTable(shortcuts: readonly ForwardedShortcut[]): Map<string, string> {
  const table = new Map<string, string>();
  for (const s of shortcuts) {
    const chord = normalizeChord(s.chord);
    if (chord !== undefined) table.set(chord, s.commandId);
  }

  return table;
}

/** The chords behind which typing is held (ADR 0887). */
export function buildHoldingChords(shortcuts: readonly ForwardedShortcut[]): Set<string> {
  return new Set(shortcuts.filter((s) => s.holdTyping === true).map((s) => normalizeChord(s.chord)).filter((c) => c !== undefined));
}

/** Typing is held at most this long behind its shortcut, in case the command did not take the keyboard after all. */
export const HOLD_TYPING_MS = 1000;

/**
 * What a key press types: a character, or the control character of Enter, Tab and Backspace. The empty string for a key that types nothing
 * but must not reach the document either (a dead key, Delete). Undefined for every other key.
 */
export function typedBy(e: KeyboardEvent): string | undefined {
  // AltGr reports Ctrl and Alt, and types.
  if ((e.ctrlKey || e.altKey || e.metaKey) && !e.getModifierState('AltGraph')) return undefined;
  switch (e.key) {
    case 'Enter':
      return '\n';
    case 'Tab':
      return e.shiftKey ? undefined : '\t';
    case 'Backspace':
      return '\b';
    case 'Delete':
    case 'Dead':
      return '';
    default:
      return /^.$/u.test(e.key) ? e.key : undefined;
  }
}

export type ZoomKey = 'in' | 'out' | 'reset';

/** Ctrl+= / Ctrl+Shift+= / Ctrl+NumpadAdd zoom in, Ctrl+- zooms out, Ctrl+0 resets (SPEC 5.2). */
export function zoomKeyOf(chord: string): ZoomKey | undefined {
  switch (chord) {
    case 'Ctrl+Equal':
    case 'Ctrl+Shift+Equal':
    case 'Ctrl+NumpadAdd':
      return 'in';
    case 'Ctrl+Minus':
    case 'Ctrl+NumpadSubtract':
      return 'out';
    case 'Ctrl+Digit0':
    case 'Ctrl+Numpad0':
      return 'reset';
    default:
      return undefined;
  }
}

export const ZOOM_MIN = 0.25;
export const ZOOM_MAX = 5;

/**
 * The content zoom steps (ADR 0734): Chromium's preset zoom factors, the steps the isolated HTML view's own Ctrl+wheel zoom
 * takes, rounded to two decimals. Core has the same list (`ZoomLevels.Steps`); both are tested against it.
 */
export const ZOOM_STEPS: readonly number[] = [0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5];

/** Zoom factors closer than this are the same zoom. */
const ZOOM_TOLERANCE = 0.005;

/**
 * The next zoom factor (ADR 0734): the next step of `ZOOM_STEPS` up or down (a factor between steps goes to the nearer step
 * in that direction), clamped to the settings range (0.25..5). `reset` returns `defaultZoom`, the `editor.zoom` setting.
 */
export function stepZoom(zoom: number, key: ZoomKey, defaultZoom = 1): number {
  if (key === 'reset') return clampZoom(defaultZoom);
  const z = clampZoom(zoom);
  if (key === 'in') return ZOOM_STEPS.find((step) => step > z + ZOOM_TOLERANCE) ?? ZOOM_MAX;
  for (let i = ZOOM_STEPS.length - 1; i >= 0; i--) {
    const step = ZOOM_STEPS[i];
    if (step !== undefined && step < z - ZOOM_TOLERANCE) return step;
  }

  return ZOOM_MIN;
}

/** Clamps to 0.25..5 and rounds to two decimals; anything not finite is 1. */
export function clampZoom(zoom: number): number {
  if (!Number.isFinite(zoom)) return 1;
  return Math.round(Math.min(ZOOM_MAX, Math.max(ZOOM_MIN, zoom)) * 100) / 100;
}

/** True when both are the same zoom (two decimals). */
export function sameZoom(a: number, b: number): boolean {
  return Math.abs(a - b) < ZOOM_TOLERANCE;
}

export interface KeyboardRouterOptions {
  /** Called for a forwarded chord. */
  onCommand: (commandId: string) => void;
  /** Called for each key typed behind a forwarded chord whose command takes the keyboard away (ADR 0887). */
  onTypedAhead: (commandId: string, text: string) => void;
  /** Called for a zoom key or Ctrl+wheel. */
  onZoom: (key: ZoomKey) => void;
  /** Whose keyboard it is; this computer's by default. */
  mac?: boolean;
}

/**
 * Installs the capture-phase key and wheel listeners on `target` (the window). Returns a handle
 * to replace the forwarded table (`bridge.hello`, later `shortcuts.changed`) and to uninstall.
 */
export function installKeyboardRouter(target: Window, options: KeyboardRouterOptions): { setShortcuts(shortcuts: readonly ForwardedShortcut[]): void; dispose(): void } {
  let table = new Map<string, string>();
  let holding = new Set<string>();
  // The command that is taking the keyboard away, until the page has the keyboard again.
  let held: { commandId: string; until: number } | undefined;

  const onKeyDown = (e: KeyboardEvent): void => {
    if (e.isComposing) return;
    // When the key was pressed, not now: a page that stood still gets to its keys late, and they went into the document (folio-id3t).
    if (held !== undefined && e.timeStamp >= held.until) held = undefined;
    const typed = held === undefined ? undefined : typedBy(e);
    if (held !== undefined && typed !== undefined) {
      e.preventDefault();
      e.stopImmediatePropagation();
      if (typed !== '') options.onTypedAhead(held.commandId, typed);
      return;
    }

    const chord = chordOf(e, options.mac);
    if (chord === undefined) return;
    const commandId = table.get(chord);
    if (commandId === '') return;
    if (commandId !== undefined) {
      e.preventDefault();
      e.stopImmediatePropagation();
      if (holding.has(chord)) held = { commandId, until: e.timeStamp + HOLD_TYPING_MS };
      options.onCommand(commandId);
      return;
    }

    const zoom = zoomKeyOf(chord);
    if (zoom !== undefined) {
      e.preventDefault();
      e.stopImmediatePropagation();
      options.onZoom(zoom);
    }
  };

  // Not when it loses the keyboard: a key pressed just before can still arrive after that.
  // Nor when it gets the keyboard while its tab is hidden: the shell takes that back.
  const onFocus = (): void => {
    if (target.document.visibilityState === 'visible') held = undefined;
  };

  const onWheel = (e: WheelEvent): void => {
    if (!e.ctrlKey || e.deltaY === 0) return;
    // Also stops the browser's page zoom.
    e.preventDefault();
    e.stopImmediatePropagation();
    options.onZoom(e.deltaY < 0 ? 'in' : 'out');
  };

  target.addEventListener('keydown', onKeyDown, { capture: true });
  target.addEventListener('focus', onFocus);
  target.addEventListener('wheel', onWheel, { capture: true, passive: false });
  return {
    setShortcuts(shortcuts) {
      table = buildShortcutTable(shortcuts);
      holding = buildHoldingChords(shortcuts);
    },
    dispose() {
      target.removeEventListener('keydown', onKeyDown, { capture: true });
      target.removeEventListener('focus', onFocus);
      target.removeEventListener('wheel', onWheel, { capture: true });
    },
  };
}
