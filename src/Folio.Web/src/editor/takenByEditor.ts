/**
 * Whether something inside a pane already used a key press, for the panes' own Escape handling: a listener on the pane asks
 * this instead of reading `defaultPrevented`.
 *
 * Monaco stops the event when a command of its own used the key (find widget, several cursors), so such a press never gets to
 * the pane. In a browser without the EditContext API (WebKit, the engine on macOS) Monaco types into a textarea, and there it
 * also prevents the default of every Escape, used or not. That mark says nothing, so it is not read as "taken".
 */
export function takenByEditor(e: KeyboardEvent): boolean {
  if (!e.defaultPrevented) return false;
  return !(e.key === 'Escape' && e.target instanceof Element && e.target.matches('.monaco-editor textarea'));
}
