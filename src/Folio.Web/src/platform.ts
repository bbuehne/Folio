/**
 * Which keyboard the page has (ADR 0871). The names of the keys are the same everywhere, in the host's table and here: on a Mac
 * `Ctrl` is the Command key, `Alt` the Option key and `Win` the Control key.
 */

/** True on macOS, by the same sign Monaco goes by, so the page and the editor always agree on which key is which. */
export const isMac: boolean = typeof navigator !== 'undefined' && navigator.userAgent.includes('Macintosh');

/** The two modifier keys that change places. */
export interface CommandModifiers {
  readonly ctrlKey: boolean;
  readonly metaKey: boolean;
}

/** `Ctrl` of a shortcut: Command on a Mac. */
export function hasCtrl(e: CommandModifiers, mac: boolean = isMac): boolean {
  return mac ? e.metaKey : e.ctrlKey;
}

/** `Win` of a shortcut: the Windows key, which belongs to Windows; Control on a Mac, which shortcuts may use. */
export function hasWin(e: CommandModifiers, mac: boolean = isMac): boolean {
  return mac ? e.ctrlKey : e.metaKey;
}

const MAC_MODIFIERS: readonly (readonly [string, string])[] = [
  ['Win', '⌃'],
  ['Alt', '⌥'],
  ['Shift', '⇧'],
  ['Ctrl', '⌘'],
];

/** A shortcut such as `Alt+Enter` as people read it: as it is, or with the symbols of a Mac's menus ("⌥Return"). */
export function shownKeys(shortcut: string, mac: boolean = isMac): string {
  if (!mac) return shortcut;
  const parts = shortcut.split('+');
  const key = parts.pop() ?? '';
  return MAC_MODIFIERS.map(([name, symbol]) => (parts.includes(name) ? symbol : '')).join('') + (key === 'Enter' ? 'Return' : key);
}
