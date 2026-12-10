/**
 * The page renderers of the math and code blocks (folio-7aq.6, folio-7aq.10; ADR 0260, 0263, 0266).
 *
 * - Math: the worker already rendered the formula; the page waits for the KaTeX fonts its layout asks
 *   for, so render-complete (and Folio.Snap) never sees fallback glyphs.
 * - Code: a small toolbar per block (app UI built here, not document content): Copy, and the line
 *   number toggle. The toolbar holds no text nodes (labels are CSS content and `aria-label`) and is
 *   `user-select: none`, so it is never part of copied text; Copy writes the `code` element's text,
 *   which is exactly the code. Line numbers are a CSS counter on `.line` (generated content, not copied).
 *   The toggle is one page-wide state for every code block (ADR 0266), remembered in `localStorage`.
 *
 * Clicks are handled by delegation on the preview root, so cloned blocks (patch.ts copies duplicates)
 * work without listeners of their own.
 */
// KaTeX's stylesheet and fonts (woff2 only, vite.config.ts), then Folio's math and code styles.
import 'katex/dist/katex.min.css';
import './math.css';
import './code.css';
import type { PageBlockRenderer } from './asyncBlockHost';

export const LINE_NUMBERS_CLASS = 'folio-code-line-numbers';
export const LINE_NUMBERS_STORAGE_KEY = 'folio.preview.codeLineNumbers';
const ACTION = 'data-folio-code-action';
const COPIED_MS = 1500;

/** Waits for the fonts the document's current layout needs (KaTeX's, ADR 0263). */
export function mathFontsRenderer(): PageBlockRenderer {
  return {
    kind: 'math',
    mount(el) {
      const fonts = el.ownerDocument.fonts as FontFaceSet | undefined; // absent in some test DOMs
      if (fonts === undefined) return undefined;
      // Layout requests the faces the new formula uses; `ready` then waits for those loads.
      el.getBoundingClientRect();
      return fonts.status === 'loaded' ? undefined : fonts.ready.then(() => undefined);
    },
  };
}

export interface ClipboardWriter {
  writeText(text: string): Promise<void>;
}

export interface CodeToolsOptions {
  /** The preview root (click delegation, the line-number class). */
  readonly root: HTMLElement;
  /** `navigator.clipboard` by default. */
  readonly clipboard?: ClipboardWriter | undefined;
  /** `localStorage` by default (absent or failing: the state is kept in memory). */
  readonly storage?: Pick<Storage, 'getItem' | 'setItem'> | undefined;
}

/** Copy (with a fallback through a hidden textarea and `execCommand('copy')`). */
async function copyText(doc: Document, text: string, clipboard: ClipboardWriter | undefined): Promise<boolean> {
  if (clipboard !== undefined) {
    try {
      await clipboard.writeText(text);
      return true;
    } catch {
      // Fall through: a denied or unavailable async clipboard.
    }
  }

  const area = doc.createElement('textarea');
  area.value = text;
  area.setAttribute('readonly', '');
  area.style.position = 'fixed';
  area.style.opacity = '0';
  doc.body.appendChild(area);
  try {
    area.select();
    // eslint-disable-next-line @typescript-eslint/no-deprecated -- the only synchronous fallback
    return doc.execCommand('copy');
  } finally {
    area.remove();
  }
}

/** The code block toolbar and its page-wide state. */
export class CodeTools {
  readonly #root: HTMLElement;
  readonly #clipboard: ClipboardWriter | undefined;
  readonly #storage: Pick<Storage, 'getItem' | 'setItem'> | undefined;
  readonly #onClick: (e: MouseEvent) => void;
  #lineNumbers: boolean;
  /** The last copy (for tests and diagnostics). */
  lastCopied: string | undefined;

  constructor(options: CodeToolsOptions) {
    this.#root = options.root;
    this.#clipboard = options.clipboard;
    this.#storage = options.storage;
    let stored: string | null;
    try {
      stored = this.#storage?.getItem(LINE_NUMBERS_STORAGE_KEY) ?? null;
    } catch {
      stored = null;
    }

    this.#lineNumbers = stored === '1';
    this.#root.classList.toggle(LINE_NUMBERS_CLASS, this.#lineNumbers);
    this.#onClick = (e) => {
      this.#click(e);
    };
    this.#root.addEventListener('click', this.#onClick);
  }

  get lineNumbers(): boolean {
    return this.#lineNumbers;
  }

  /** Shows or hides line numbers in every code block and remembers the choice. */
  setLineNumbers(on: boolean): void {
    this.#lineNumbers = on;
    this.#root.classList.toggle(LINE_NUMBERS_CLASS, on);
    for (const button of this.#root.querySelectorAll(`[${ACTION}="lines"]`)) button.setAttribute('aria-pressed', String(on));
    try {
      this.#storage?.setItem(LINE_NUMBERS_STORAGE_KEY, on ? '1' : '0');
    } catch {
      // Storage unavailable: kept for this page only.
    }
  }

  dispose(): void {
    this.#root.removeEventListener('click', this.#onClick);
  }

  /** The page renderer that adds the toolbar to each new code block. */
  renderer(): PageBlockRenderer {
    return {
      kind: 'code',
      mount: (el) => {
        if (el.querySelector(':scope > .folio-code-tools') !== null) return; // a clone already has one
        const doc = el.ownerDocument;
        const tools = doc.createElement('div');
        tools.className = 'folio-code-tools';
        const copy = doc.createElement('button');
        copy.type = 'button';
        copy.className = 'folio-code-button folio-code-copy';
        copy.setAttribute(ACTION, 'copy');
        copy.setAttribute('aria-label', 'Copy code');
        copy.title = 'Copy code';
        const lines = doc.createElement('button');
        lines.type = 'button';
        lines.className = 'folio-code-button folio-code-lines';
        lines.setAttribute(ACTION, 'lines');
        lines.setAttribute('aria-label', 'Line numbers');
        lines.setAttribute('aria-pressed', String(this.#lineNumbers));
        lines.title = 'Show or hide line numbers';
        tools.append(copy, lines);
        el.insertBefore(tools, el.firstChild);
      },
    };
  }

  #click(e: MouseEvent): void {
    const target = e.target;
    if (!(target instanceof Element)) return;
    const button = target.closest(`[${ACTION}]`);
    if (button === null || !this.#root.contains(button)) return;
    e.preventDefault();
    e.stopPropagation();
    const action = button.getAttribute(ACTION);
    if (action === 'lines') {
      this.setLineNumbers(!this.#lineNumbers);
      return;
    }

    if (action !== 'copy') return;
    const code = button.closest('.folio-code')?.querySelector(':scope > code');
    if (code === null || code === undefined) return;
    const text = code.textContent;
    void copyText(this.#root.ownerDocument, text, this.#clipboard).then((ok) => {
      if (!ok) {
        button.setAttribute('data-folio-copied', 'failed');
        return;
      }

      this.lastCopied = text;
      button.setAttribute('data-folio-copied', 'true');
      setTimeout(() => {
        button.removeAttribute('data-folio-copied');
      }, COPIED_MS);
    });
  }
}
