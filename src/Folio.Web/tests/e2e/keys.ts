/**
 * The keys the tests press, where a Mac has others (folio-kgc.4, ADR 0871). Playwright's own `ControlOrMeta` covers Command for
 * Ctrl; these are the ones with another key as well. Everywhere else they are the Windows keys.
 */
const mac = process.platform === 'darwin';

export const DOCUMENT_START = mac ? 'Meta+ArrowUp' : 'Control+Home';
export const DOCUMENT_END = mac ? 'Meta+ArrowDown' : 'Control+End';
export const REDO = mac ? 'Meta+Shift+Z' : 'Control+Y';
/** Monaco's own key for its replace box. */
export const EDITOR_REPLACE = mac ? 'Alt+Meta+f' : 'Control+h';
/** Shows and hides the outline. */
/** The page's own key. On a Mac the shell's command has the key and the page has none (ADR 0897). */
export const OUTLINE = mac ? undefined : 'Alt+Shift+KeyO';

/** The key to press here for `key`, a Windows key from the test data that the host's tests read too. */
export const keyHere = (key: string): string =>
  ({ 'Control+Home': DOCUMENT_START, 'Control+End': DOCUMENT_END, 'Control+Y': REDO })[key] ?? key.replace('Control+', 'ControlOrMeta+');
