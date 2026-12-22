/**
 * Lays out a hidden sample of the preview's text styles once, while the page is idle, so the first render of a document
 * does not pay for the browser's first use of its fonts (folio-3h5, ADR 0807 fourth and sixth addenda).
 *
 * In Edge traces of the e2e document's first render (CPU throttled 4x), the frame after the first slice was one layout of
 * only 80 layout objects that took 82 to 110 ms: nearly all of it text shaping that loaded fonts for the first time
 * (`FontCache::GetFontPlatformData`, `FontDataManager` mapping font files, `FontCache::FallbackFontForCharacter`). Later
 * documents on the same page did not pay it. Laying out this sample first brought that frame's style and layout, for the
 * first 4,000 characters of the document, from 114 to 130 ms to 51 to 59 ms (4x, three runs each). The rest was fallback
 * fonts in weights and slants the sample showed only Latin text in. It now shows every script in each of them, and a first
 * render of such text maps no font file (tests/e2e/fontWarmup.spec.ts). The cost moves to idle tasks after the page
 * starts; it is not removed.
 *
 * The sample is app markup built with `createElement`, never user content; it is outside the preview pane (which may be
 * `display: none`), invisible, out of the accessibility tree, and each part is removed in the task that added it.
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
const SCRIPTS = [
  'é ü ï ß ñ ç ø å Œ – — … “ ” ‘ ’ « » • · © ® ™ € £ ¥ ° ± × ÷ αβγ Ωμπ Привет עברית',
  '📄 ✅ ⚠️ 🙂 🚀 👍',
  'العربية',
  '日本語のかなカナ 中文简体 繁體中文',
  '한국어',
  'हिन्दी ไทย',
  '→ ← ↑ ↓ ↩ ✓ ✗ ≤ ≥ ≠ ∞',
];

type Add = (parent: HTMLElement, tag: string, className?: string) => HTMLElement;

/** One task of the warm-up: elements with text for the sample article. */
type Part = (article: HTMLElement, add: Add) => void;

/** Builds the element of one text style in the article and returns it. */
type Style = (article: HTMLElement, add: Add) => HTMLElement;

/**
 * The parts for a style with font files of its own (a weight, slant or family). The other scripts belong in each of them,
 * not only in body text: the browser looks a fallback font up per weight and slant, and maps a separate file for each.
 * With them in body text only, the first heading with an emoji still mapped four files in the first frame of the render
 * (folio-3h5, ADR 0807 sixth addendum).
 *
 * Mapping a file that is not in memory yet can take long, so a part maps about one: first the families the browser goes
 * through for a character it has not found (`families`), each alone, then each group of scripts.
 */
function typefaceParts(style: Style, families: readonly string[]): Part[] {
  return [
    ...families.map((family): Part => (article, add) => {
      const el = style(article, add);
      el.style.fontFamily = family;
      el.textContent = ASCII;
    }),
    ...[ASCII, ...SCRIPTS].map((text): Part => (article, add) => {
      style(article, add).textContent = text;
    }),
  ];
}

/** The families of `--folio-md-font` and `--folio-md-mono` that Windows has, and the browser's own last resort. */
const BODY_FAMILIES = ["'Segoe UI'", 'Arial', "'Times New Roman'"];
const MONO_FAMILIES = ["'Cascadia Code'", 'Consolas', "'Courier New'"];

/** A highlighted code block (code.css), whose tokens can be italic (`fi`) and semibold (`fb`). */
const token = (cls: string): Style => (article, add) => add(add(add(article, 'pre', 'folio-code'), 'code'), 'span', cls);

/** The whole sample, the most common styles first. */
const PARTS: readonly Part[] = [
  ...typefaceParts((article, add) => add(article, 'p'), BODY_FAMILIES),
  ...typefaceParts((article, add) => add(add(article, 'p'), 'strong'), BODY_FAMILIES),
  // Headings use the bold files at sizes of their own.
  ...['h1', 'h2', 'h3', 'h4', 'h5', 'h6'].map((tag): Part => (article, add) => {
    add(article, tag).textContent = [ASCII, ...SCRIPTS].join(' ');
  }),
  ...typefaceParts((article, add) => add(add(article, 'p'), 'code'), MONO_FAMILIES),
  // Styles that differ only in size, and the font of the code toolbar's button.
  (article, add) => {
    add(add(article, 'p'), 'small').textContent = ASCII;
    add(add(article, 'pre'), 'code').textContent = ASCII;
    const row = add(add(add(article, 'table'), 'tbody'), 'tr');
    add(row, 'th').textContent = ASCII;
    add(row, 'td').textContent = ASCII;
    add(add(article, 'pre', 'folio-code'), 'button', 'folio-code-button').textContent = ASCII;
  },
  ...typefaceParts((article, add) => add(add(article, 'p'), 'em'), BODY_FAMILIES),
  ...typefaceParts(token('fi'), MONO_FAMILIES),
  ...typefaceParts(token('fb'), MONO_FAMILIES),
  ...typefaceParts((article, add) => add(add(add(article, 'p'), 'strong'), 'em'), BODY_FAMILIES),
];

/** How many measures ({@link FONT_WARMUP_MEASURE}) a finished warm-up has recorded. */
export const FONT_WARMUP_PARTS = PARTS.length;

/** One part of the sample in a hidden host with the preview pane's classes. */
function sample(doc: Document, paneClass: string, part: Part): HTMLElement {
  const host = doc.createElement('div');
  host.className = paneClass;
  host.setAttribute('aria-hidden', 'true');
  host.dataset['folioFontWarmup'] = '';
  // Inline style wins over the pane's own layout rules: off-screen, invisible, no effect on the page's layout or scroll.
  host.style.cssText = 'position:fixed;left:-10000px;top:0;width:640px;height:auto;overflow:hidden;visibility:hidden;pointer-events:none;contain:layout paint;';
  const article = doc.createElement('article');
  article.className = 'folio-markdown';
  part(article, (parent, tag, className) => {
    const el = doc.createElement(tag);
    if (className !== undefined) el.className = className;
    parent.appendChild(el);
    return el;
  });
  host.appendChild(article);
  return host;
}

/**
 * The User Timing measure each part of the warm-up records (folio-3h5): when it ran and how long it took, so a slow first frame on a
 * CI runner can be told apart from a warm-up that had not run yet (the e2e spec prints it).
 */
export const FONT_WARMUP_MEASURE = 'folio-font-warmup';

/** Lays one part of the sample out once (forced), then removes it. */
function warmPart(pane: HTMLElement, part: Part): void {
  const doc = pane.ownerDocument;
  const start = performance.now();
  const host = sample(doc, pane.className, part);
  doc.body.appendChild(host);
  host.getBoundingClientRect(); // forces style and layout, so the text is shaped (and its fonts looked up) now
  host.remove();
  if (typeof performance.measure === 'function') performance.measure(FONT_WARMUP_MEASURE, { start, end: performance.now() });
}

/** An idle callback goes on with the next part while at least this much of its idle time is left. */
const MIN_IDLE_MS = 15;

/**
 * Warms the preview's fonts in idle callbacks (each at the latest after `timeoutMs`), so input and the document's opening
 * are served in between: a callback lays out parts while it has idle time left, and at least one. Resolves after the last.
 */
export async function warmPreviewFontsWhenIdle(pane: HTMLElement, timeoutMs = 1000): Promise<void> {
  const view = pane.ownerDocument.defaultView;
  const idle = (): Promise<IdleDeadline | undefined> =>
    new Promise((resolve) => {
      if (view !== null && typeof view.requestIdleCallback === 'function') view.requestIdleCallback(resolve, { timeout: timeoutMs });
      else setTimeout(() => { resolve(undefined); }, 0);
    });
  let deadline: IdleDeadline | undefined;
  for (const part of PARTS) {
    if (deadline === undefined || deadline.timeRemaining() < MIN_IDLE_MS) deadline = await idle();
    warmPart(pane, part);
  }
}
