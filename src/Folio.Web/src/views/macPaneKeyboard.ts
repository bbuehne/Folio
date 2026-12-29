/**
 * Keeps the keyboard in the rendered view of the Mac app (folio-kgc.53). WebKit there does two things to a pane that has the focus:
 *
 * - Escape that nobody used takes the focus away, and the arrow keys no longer scroll. So it is marked as used here, last of all.
 * - After a click in the text, Shift+Tab goes back from the clicked place to the pane around it, which has the focus already. WebKit
 *   then stays at the clicked place, and every further press ends at the pane again. Giving the pane the focus anew moves it on.
 */
import { usedByInputMethod } from '../editor/composing';

/** Call this after everything else on the page that listens for Escape. Returns what takes it off again. */
export function keepPaneKeyboard(pane: HTMLElement): () => void {
  const doc = pane.ownerDocument;
  const view = doc.defaultView as Window;
  const onKeyDown = (e: KeyboardEvent): void => {
    if (e.key !== 'Escape' || e.ctrlKey || e.altKey || e.metaKey || e.shiftKey || usedByInputMethod(e)) return;
    if (e.target instanceof Node && pane.contains(e.target)) e.preventDefault();
  };
  // On release: the browser has moved the focus by then, or left it.
  const onKeyUp = (e: KeyboardEvent): void => {
    if (e.key !== 'Tab' || !e.shiftKey || e.ctrlKey || e.metaKey || doc.activeElement !== pane) return;
    pane.blur();
    pane.focus({ preventScroll: true });
  };
  view.addEventListener('keydown', onKeyDown);
  view.addEventListener('keyup', onKeyUp);
  return () => {
    view.removeEventListener('keydown', onKeyDown);
    view.removeEventListener('keyup', onKeyUp);
  };
}
