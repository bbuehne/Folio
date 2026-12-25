/** The key code browsers give a keydown that an input method used (UI Events, "keyCode for keydown and keyup events"). */
const INPUT_METHOD_KEY_CODE = 229;

/**
 * Whether an input method (Japanese, Chinese, Korean, ...) used this key press, so the page must leave it alone.
 *
 * `isComposing` alone is not enough: in WebKit, the engine on macOS, the input method can finish before the page gets the
 * keydown. The Return that accepts a word, or the Escape that drops it, then arrives with `isComposing` false, and only the
 * key code says whose key it was.
 */
export function usedByInputMethod(e: KeyboardEvent): boolean {
  // eslint-disable-next-line @typescript-eslint/no-deprecated -- nothing newer carries this in WebKit
  return e.isComposing || e.keyCode === INPUT_METHOD_KEY_CODE;
}
