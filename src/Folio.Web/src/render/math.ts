/**
 * Math rendering in the render worker (folio-7aq.6, ADR 0262).
 *
 * KaTeX is loaded on the first formula (`prepare`, a separate chunk) and runs here, off the page's main
 * thread. `renderToString` output is parsed into hast and passed through the math scope allowlist
 * (`blockPolicy.ts`) before it goes anywhere. Options, all fixed:
 *
 * - `trust: false`: `\href`, `\url`, `\includegraphics`, `\htmlClass`, `\htmlId`, `\htmlStyle` and
 *   `\htmlData` render as their source text in the error colour, never as links, images or attributes;
 * - `output: 'html'` (no MathML: the allowlist has no MathML; the formula's source is the accessible
 *   name, ADR 0262); `strict: 'ignore'`; `throwOnError: true`, so a bad formula becomes Folio's inline
 *   error box with KaTeX's message instead of red source text;
 * - `maxSize: 50` (em), `maxExpand: 1000`, and a fresh `macros` object per formula, so `\gdef` in one
 *   formula cannot change another (which would also make the cache wrong).
 *
 * DOM-free.
 */
import type { ElementContent } from 'hast';
import { fromHtml } from 'hast-util-from-html';
import { sanitizeScopedTree } from './blockPolicy';

type Katex = typeof import('katex').default;

export const KATEX_OPTIONS = {
  output: 'html',
  throwOnError: true,
  trust: false,
  strict: 'ignore',
  maxSize: 50,
  maxExpand: 1000,
  globalGroup: false,
} as const;

/** The longest formula rendered; a longer one is an error box (KaTeX's cost grows with the input). */
export const MAX_FORMULA_LENGTH = 20_000;

/** A formula's rendering: the children of the math block (shared through the cache: do not change them). */
export interface MathRendering {
  readonly children: readonly ElementContent[];
  readonly error: string | null;
}

function text(value: string): ElementContent {
  return { type: 'text', value };
}

/** The children of a math scope root, through the math allowlist (`blockPolicy.ts`). */
function checked(children: ElementContent[]): ElementContent[] {
  return sanitizeScopedTree('math', { type: 'element', tagName: 'span', properties: {}, children }).children;
}

/** The error box's content: a title, KaTeX's message, the source. */
export function errorChildren(message: string, tex: string): ElementContent[] {
  return checked([
    { type: 'element', tagName: 'span', properties: { className: ['folio-block-error-title'] }, children: [text('Math error')] },
    text(` ${message} `),
    { type: 'element', tagName: 'code', properties: { className: ['folio-block-error-source'] }, children: [text(tex)] },
  ]);
}

function messageOf(e: unknown): string {
  if (e !== null && typeof e === 'object' && 'rawMessage' in e && typeof e.rawMessage === 'string') {
    const position = 'position' in e && typeof e.position === 'number' ? ` (at position ${String(e.position + 1)})` : '';
    return `${e.rawMessage}${position}`;
  }

  return e instanceof Error ? e.message : String(e);
}

export class MathRenderer {
  #katex: Katex | undefined;
  #loading: Promise<void> | undefined;
  #loadError: string | undefined;

  get ready(): boolean {
    return this.#katex !== undefined || this.#loadError !== undefined;
  }

  /** Loads KaTeX. Never rejects: if it cannot load, every formula renders as an error box saying so. */
  prepare(): Promise<void> {
    this.#loading ??= import('katex').then(
      (mod) => {
        this.#katex = mod.default;
      },
      (e: unknown) => {
        this.#loadError = `KaTeX could not be loaded: ${messageOf(e)}`;
      },
    );
    return this.#loading;
  }

  /** Renders `tex`. Must only be called when {@link ready}. */
  render(tex: string, display: boolean): MathRendering {
    const katex = this.#katex;
    if (katex === undefined) {
      const message = this.#loadError ?? 'KaTeX is not loaded.';
      return { children: errorChildren(message, tex), error: message };
    }

    if (tex.length > MAX_FORMULA_LENGTH) {
      const message = `The formula is longer than ${String(MAX_FORMULA_LENGTH)} characters.`;
      return { children: errorChildren(message, tex), error: message };
    }

    let html: string;
    try {
      html = katex.renderToString(tex, { ...KATEX_OPTIONS, displayMode: display, macros: {} });
    } catch (e) {
      const message = messageOf(e);
      return { children: errorChildren(message, tex), error: message };
    }

    // Through the math scope allowlist (the caller builds the scope root itself).
    const parsed = fromHtml(html, { fragment: true });
    return { children: checked(parsed.children.filter((c): c is ElementContent => c.type === 'element' || c.type === 'text')), error: null };
  }
}
