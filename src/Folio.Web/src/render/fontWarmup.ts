/**
 * Lays out a hidden sample of the preview's text styles once, while the page is idle, so the first render of a document
 * pays less for the browser's first use of its fonts (folio-3h5, ADR 0807 fourth addendum).
 *
 * In Edge traces of the e2e document's first render (CPU throttled 4x), the frame after the first slice was one layout of
 * only 80 layout objects that took 82 to 110 ms: nearly all of it text shaping that loaded fonts for the first time
 * (`FontCache::GetFontPlatformData`, `FontDataManager` mapping font files, `FontCache::FallbackFontForCharacter`). Later
 * documents on the same page did not pay it. Laying out this sample first brought that frame's style and layout, for the
 * first 4,000 characters of the document, from 114 to 130 ms to 51 to 59 ms (4x, three runs each); the rest is fallback
 * fonts for the size and weight combinations the sample does not cover. The cost moves to an idle task after the page
 * starts; it is not removed.
 *
 * The sample is app markup built with `createElement`, never user content; it is outside the preview pane (which may be
 * `display: none`), invisible, out of the accessibility tree and removed in the same task.
 */

/**
 * Every printable ASCII character. The first-time cost is per font, size and glyph (measured in Edge at 4x: a paragraph
 * 14 ms, then bold 12, italic 13, each heading size 5 to 6, inline code 7, the ten digits alone 7, and any of them again
 * under 2 ms), so each style of the sample shows all of them.
 */
const ASCII = Array.from({ length: 95 }, (_, i) => String.fromCharCode(32 + i)).join('');

/**
 * Characters the preview's fonts may not have, so the browser looks for a fallback font (and maps its file) the first
 * time one appears: accented Latin, punctuation and symbols, Greek, Cyrillic, Hebrew, Arabic, Devanagari, Thai, Chinese,
 * Japanese, Korean and emoji. The e2e document has accented Latin, Arabic, Japanese and an emoji; its first frame mapped
 * Segoe UI Emoji (12.9 MB) among five font files, with 15 fallback lookups (44 ms of a 67 ms layout at 4x).
 */
const SCRIPTS =
  'é ü ï ß ñ ç ø å Œ – — … “ ” ‘ ’ « » • · → ← ↑ ↓ ↩ ✓ ✗ © ® ™ € £ ¥ ° ± × ÷ ≤ ≥ ≠ ∞ αβγ Ωμπ ' +
  'Привет עברית العربية हिन्दी ไทย 中文简体 繁體中文 日本語のかなカナ 한국어 📄 ✅ ⚠️ 🙂 🚀 👍';

/** The preview styles whose fonts the sample uses: body text, bold, italic, headings, inline and block code, a table. */
function sample(doc: Document, paneClass: string): HTMLElement {
  const host = doc.createElement('div');
  host.className = paneClass;
  host.setAttribute('aria-hidden', 'true');
  host.dataset['folioFontWarmup'] = '';
  // Inline style wins over the pane's own layout rules: off-screen, invisible, no effect on the page's layout or scroll.
  host.style.cssText = 'position:fixed;left:-10000px;top:0;width:640px;height:auto;overflow:hidden;visibility:hidden;pointer-events:none;contain:layout paint;';
  const article = doc.createElement('article');
  article.className = 'folio-markdown';
  const add = (parent: HTMLElement, tag: string, text?: string): HTMLElement => {
    const el = doc.createElement(tag);
    if (text !== undefined) el.textContent = text;
    parent.appendChild(el);
    return el;
  };

  for (const tag of ['h1', 'h2', 'h3', 'h4', 'h5', 'h6']) add(article, tag, ASCII);
  const p = add(article, 'p', `${ASCII} ${SCRIPTS}`);
  for (const tag of ['strong', 'em', 'code', 'a', 'small']) add(p, tag, ASCII);
  add(add(p, 'strong'), 'em', ASCII);
  add(add(article, 'pre'), 'code', ASCII);
  // A highlighted code block (code.css): italic and semibold tokens in the monospace font, and its toolbar's button font.
  const pre = add(article, 'pre');
  pre.className = 'folio-code';
  const code = add(pre, 'code', ASCII);
  for (const cls of ['fi', 'fb']) add(code, 'span', ASCII).className = cls;
  add(pre, 'button', ASCII).className = 'folio-code-button';
  const row = add(add(add(article, 'table'), 'tbody'), 'tr');
  add(row, 'th', ASCII);
  add(row, 'td', ASCII);
  add(add(article, 'blockquote'), 'p', ASCII);
  add(add(article, 'ul'), 'li', ASCII);
  host.appendChild(article);
  return host;
}

/**
 * The User Timing measure each warm-up records (folio-3h5): when it ran and how long it took, so a slow first frame on a
 * CI runner can be told apart from a warm-up that had not run yet (the e2e spec prints it).
 */
export const FONT_WARMUP_MEASURE = 'folio-font-warmup';

/** Lays the sample out once (forced), then removes it. Returns the time it took, for tests and diagnostics. */
export function warmPreviewFonts(pane: HTMLElement, now: () => number = () => performance.now()): number {
  const doc = pane.ownerDocument;
  const markStart = performance.now();
  const start = now();
  const host = sample(doc, pane.className);
  doc.body.appendChild(host);
  host.getBoundingClientRect(); // forces style and layout, so the text is shaped (and its fonts looked up) now
  host.remove();
  const elapsed = now() - start;
  if (typeof performance.measure === 'function') performance.measure(FONT_WARMUP_MEASURE, { start: markStart, end: performance.now() });
  return elapsed;
}

/** Runs {@link warmPreviewFonts} when the page is next idle (at the latest after `timeoutMs`). */
export function warmPreviewFontsWhenIdle(pane: HTMLElement, timeoutMs = 1000): void {
  const view = pane.ownerDocument.defaultView;
  const run = (): void => {
    warmPreviewFonts(pane);
  };
  if (view !== null && typeof view.requestIdleCallback === 'function') view.requestIdleCallback(run, { timeout: timeoutMs });
  else setTimeout(run, 0);
}
