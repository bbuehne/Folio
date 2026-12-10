/**
 * The async-block stage of the render worker (folio-7aq.6, folio-7aq.10; ADR 0260).
 *
 * Runs on the finished, sanitized preview tree (after `sanitizePreviewTree`). It finds the elements the
 * Markdown pipeline produced for constructs that need a renderer and replaces each with a scope root
 * carrying `data-folio-block="<kind>"`:
 *
 * | Markdown                              | sanitized tree                                   | becomes                          |
 * |---------------------------------------|--------------------------------------------------|----------------------------------|
 * | `$x$`, `$$x$$` in a paragraph         | `code.language-math.math-inline`                 | `span.folio-math[data-folio-block=math]` |
 * | `$$` block, ```` ```math ````         | `pre > code.language-math`                       | `div.folio-math[data-folio-block=math]`  |
 * | any other fenced or indented code     | `pre > code(.language-x)`                        | `pre.folio-code[data-folio-block=code]`  |
 *
 * Raw HTML in the document that has the same shape after sanitization is treated the same (as GitHub
 * does); it goes through the same renderers and the same scoped allowlist, so it gains nothing.
 *
 * Rendering happens here, in the worker, for math (KaTeX) and code (Shiki): both produce strings or
 * tokens without a DOM, and doing it here keeps the page's main thread (and typing) free. The output is
 * checked against the scope's allowlist (`blockPolicy.ts`) before it leaves the worker, and again on the
 * page (`patch.ts`, DOMPurify). Kinds that need the page's DOM (Mermaid, Vega, maps: folio-7aq.7 to .9)
 * emit only their scope root here and are rendered by the page's {@link AsyncBlockHost} (`asyncBlockHost.ts`).
 *
 * Caching: each rendering is cached by its content (kind, display mode or language, source text), so a
 * keystroke elsewhere in the document never re-renders a formula or re-highlights a block. Cached
 * subtrees are shared between renders and marked stable for `blocks.ts`; nothing may change them.
 *
 * Loading: KaTeX and each grammar are chunks loaded on first use. {@link AsyncBlockStage.prepare} returns
 * a promise when something the tree needs is not loaded yet; the worker awaits it before {@link apply}, so
 * a response never contains a half-rendered block. `apply` alone (tests, or a renderer used synchronously)
 * renders what it can: formulas as error boxes saying KaTeX is not loaded, code plain.
 *
 * DOM-free.
 */
import type { Element, ElementContent, Properties, Root as HastRoot, RootContent } from 'hast';
import { BLOCK_ATTRIBUTE, type BlockKind, sanitizeScopedTree } from './blockPolicy';
import { markStable } from './blocks';
import { CodeHighlighter, type CodeRendering, grammarFor } from './highlight';
import { MathRenderer, type MathRendering } from './math';
import { mermaidPlaceholder } from './mermaidPolicy';
import { mapScopeRoot } from './mapBlock';
import { isMapLanguage, type MapLanguage } from './mapPolicy';
import { vegaScopeRoot } from './vegaBlock';
import { isVegaLanguage } from './vegaPolicy';

/** Counts of the last {@link AsyncBlockStage.apply}. */
export interface AsyncBlockCounts {
  /** Math blocks (inline and display). */
  math: number;
  /** Code blocks. */
  code: number;
  /** Code blocks that were highlighted (the others are plain: unknown language, too long, not loaded). */
  highlighted: number;
  /** Blocks that render as an inline error box (a bad formula). Feeds `render.completed.blockErrors`. */
  errors: number;
}

/** A small LRU over a Map (insertion order). */
class Lru<V> {
  readonly #map = new Map<string, V>();
  readonly #max: number;

  constructor(max: number) {
    this.#max = max;
  }

  get(key: string): V | undefined {
    const value = this.#map.get(key);
    if (value !== undefined) {
      this.#map.delete(key);
      this.#map.set(key, value);
    }

    return value;
  }

  set(key: string, value: V): void {
    this.#map.delete(key);
    this.#map.set(key, value);
    while (this.#map.size > this.#max) {
      const oldest = this.#map.keys().next().value;
      if (oldest === undefined) break;
      this.#map.delete(oldest);
    }
  }

  get size(): number {
    return this.#map.size;
  }
}

function classesOf(el: Element): string[] {
  const value = el.properties['className'];
  return Array.isArray(value) ? value.map(String) : [];
}

function textOf(node: Element | ElementContent): string {
  if (node.type === 'text') return node.value;
  if (node.type !== 'element') return '';
  let out = '';
  for (const child of node.children) out += textOf(child);
  return out;
}

const POSITION_PROPERTIES = ['dataSourceStart', 'dataSourceEnd', 'dataSourceOffsetStart', 'dataSourceOffsetEnd'] as const;

function positionsOf(el: Element): Properties {
  const out: Properties = {};
  for (const name of POSITION_PROPERTIES) {
    const value = el.properties[name];
    if (typeof value === 'number' || typeof value === 'string') out[name] = value;
  }

  return out;
}

/** What one placeholder is. */
type Found =
  | { readonly kind: 'math'; readonly tex: string; readonly display: boolean; readonly source: Element }
  | { readonly kind: 'code'; readonly code: string; readonly language: string | null; readonly source: Element }
  | { readonly kind: 'mermaid'; readonly text: string; readonly source: Element }
  | { readonly kind: 'vega'; readonly spec: string; readonly language: 'vega' | 'vega-lite'; readonly source: Element }
  | { readonly kind: 'map'; readonly text: string; readonly language: MapLanguage; readonly source: Element };

function onlyElementChild(el: Element): Element | null {
  let found: Element | null = null;
  for (const child of el.children) {
    if (child.type === 'element') {
      if (found !== null) return null;
      found = child;
    } else if (child.type === 'text' && child.value.trim().length > 0) return null;
  }

  return found;
}

/** Classifies `el` (a placeholder or not). */
function classify(el: Element): Found | null {
  if (el.tagName === 'pre') {
    const code = onlyElementChild(el);
    if (code?.tagName !== 'code') return null;
    const classes = classesOf(code);
    if (classes.includes('language-math')) return { kind: 'math', tex: textOf(code), display: true, source: el };
    if (classes.includes('language-mermaid')) return { kind: 'mermaid', text: textOf(code).replace(/\r?\n$/, ''), source: el }; // rendered on the page (ADR 0290)
    const language = classes.find((c) => c.startsWith('language-'))?.slice('language-'.length) ?? null;
    // Chart fences are rendered by the page (folio-7aq.8, ADR 0300): the worker only keeps the spec text.
    const lower = language?.toLowerCase();
    if (isVegaLanguage(lower)) return { kind: 'vega', spec: textOf(code).replace(/\r?\n$/, ''), language: lower, source: el };
    // Map fences are drawn by the page too (folio-7aq.9, ADR 0330).
    if (isMapLanguage(lower)) return { kind: 'map', text: textOf(code).replace(/\r?\n$/, ''), language: lower, source: el };
    // mdast-util-to-hast ends a code block's text with one newline that is not part of the code.
    return { kind: 'code', code: textOf(code).replace(/\r?\n$/, ''), language, source: el };
  }

  if (el.tagName === 'code') {
    const classes = classesOf(el);
    if (classes.includes('language-math') && classes.includes('math-inline')) return { kind: 'math', tex: textOf(el), display: false, source: el };
  }

  return null;
}

/** Every placeholder in document order. `pre` contents are not searched further. */
function findAll(tree: HastRoot): Found[] {
  const found: Found[] = [];
  const walk = (parent: HastRoot | Element): void => {
    const children: (RootContent | ElementContent)[] = parent.children;
    for (const child of children) {
      if (child.type !== 'element') continue;
      const f = classify(child);
      if (f !== null) found.push(f);
      else walk(child);
    }
  };
  walk(tree);
  return found;
}

function replaceAll(tree: HastRoot, replacements: ReadonlyMap<Element, Element>): void {
  const walk = (parent: HastRoot | Element): void => {
    const children: (RootContent | ElementContent)[] = parent.children;
    for (let i = 0; i < children.length; i++) {
      const child = children[i];
      if (child?.type !== 'element') continue;
      const next = replacements.get(child);
      if (next !== undefined) children[i] = next;
      else walk(child);
    }
  };
  walk(tree);
}

/** Builds a scope root from known-safe properties and checks it (shallow) against the scope allowlist. */
function scopeRoot(kind: BlockKind, tagName: string, properties: Properties, children: readonly ElementContent[]): Element {
  const root = sanitizeScopedTree(kind, { type: 'element', tagName, properties: { ...properties, dataFolioBlock: kind }, children: [] });
  root.children = [...children];
  return root;
}

export class AsyncBlockStage {
  readonly math: MathRenderer;
  readonly highlighter: CodeHighlighter;
  readonly #mathCache = new Lru<MathRendering>(2000);
  readonly #codeCache = new Lru<CodeRendering>(500);
  #counts: AsyncBlockCounts = { math: 0, code: 0, highlighted: 0, errors: 0 };

  constructor(math: MathRenderer = new MathRenderer(), highlighter: CodeHighlighter = new CodeHighlighter()) {
    this.math = math;
    this.highlighter = highlighter;
  }

  get counts(): AsyncBlockCounts {
    return this.#counts;
  }

  /** Cache sizes, for tests. */
  get cacheSizes(): { math: number; code: number } {
    return { math: this.#mathCache.size, code: this.#codeCache.size };
  }

  /**
   * Loads what `tree` needs and is not loaded (KaTeX, grammars). Null when everything is ready, so the
   * caller can stay synchronous. The promise never rejects (a failed load renders an error box or plain).
   */
  prepare(tree: HastRoot): Promise<void> | null {
    let needsMath = false;
    const grammars = new Set<string>();
    for (const found of findAll(tree)) {
      if (found.kind === 'math') needsMath ||= !this.math.ready;
      else if (found.kind === 'code') {
        const grammar = found.language === null ? null : grammarFor(found.language);
        if (grammar !== null && !this.highlighter.isReady(grammar) && !this.highlighter.hasFailed(grammar)) grammars.add(grammar);
      }
    }

    const work: Promise<void>[] = [];
    if (needsMath) work.push(this.math.prepare());
    if (grammars.size > 0) {
      work.push(
        this.highlighter.prepare(grammars).catch((e: unknown) => {
          console.warn('[highlight] Shiki could not be loaded', e);
        }),
      );
    }

    return work.length === 0 ? null : Promise.all(work).then(() => undefined);
  }

  /** Replaces every placeholder in `tree` with its rendered, scope-checked block. Mutates `tree`. */
  apply(tree: HastRoot): AsyncBlockCounts {
    const counts: AsyncBlockCounts = { math: 0, code: 0, highlighted: 0, errors: 0 };
    const replacements = new Map<Element, Element>();
    for (const found of findAll(tree)) {
      if (found.kind === 'math') {
        counts.math++;
        const rendering = this.#renderMath(found.tex, found.display);
        if (rendering.error !== null) counts.errors++;
        const display = found.display ? 'block' : 'inline';
        const classes = ['folio-math', found.display ? 'folio-math-display' : 'folio-math-inline'];
        const properties: Properties =
          rendering.error === null
            ? { className: classes, dataFolioDisplay: display, role: 'img', ariaLabel: found.tex }
            : { className: [...classes, 'folio-block-error'], dataFolioDisplay: display, dataFolioError: 'true', role: 'note' };
        if (found.display) Object.assign(properties, positionsOf(found.source));
        replacements.set(found.source, scopeRoot('math', found.display ? 'div' : 'span', properties, rendering.children));
      } else if (found.kind === 'mermaid') {
        replacements.set(found.source, sanitizeScopedTree('mermaid', mermaidPlaceholder(found.text, positionsOf(found.source))));
      } else if (found.kind === 'vega') {
        replacements.set(found.source, vegaScopeRoot(found.spec, found.language, positionsOf(found.source)));
      } else if (found.kind === 'map') {
        replacements.set(found.source, mapScopeRoot(found.text, found.language, positionsOf(found.source)));
      } else {
        counts.code++;
        const grammar = found.language === null ? null : grammarFor(found.language);
        const rendering = this.#renderCode(found.code, found.language, grammar);
        if (rendering.grammar !== null) counts.highlighted++;
        const properties: Properties = { className: ['folio-code'], ...positionsOf(found.source) };
        if (found.language !== null && /^[A-Za-z0-9_+#.-]{1,64}$/.test(found.language)) properties['dataFolioLang'] = found.language;
        replacements.set(found.source, scopeRoot('code', 'pre', properties, [rendering.code]));
      }
    }

    replaceAll(tree, replacements);
    this.#counts = counts;
    return counts;
  }

  #renderMath(tex: string, display: boolean): MathRendering {
    const key = `${display ? 'D' : 'I'}\u0000${this.math.ready ? '1' : '0'}\u0000${tex}`;
    const cached = this.#mathCache.get(key);
    if (cached !== undefined) return cached;
    const rendering = this.math.render(tex, display);
    for (const child of rendering.children) if (child.type === 'element') markStable(child);
    if (this.math.ready) this.#mathCache.set(key, rendering);
    return rendering;
  }

  #renderCode(code: string, language: string | null, grammar: string | null): CodeRendering {
    const ready = grammar !== null && this.highlighter.isReady(grammar);
    const key = `${ready ? grammar : '-'}\u0000${language ?? ''}\u0000${code}`;
    const cached = this.#codeCache.get(key);
    if (cached !== undefined) return cached;
    const raw = this.highlighter.render(code, language, ready ? grammar : null);
    // Folio builds this tree itself; it still goes through the code scope allowlist once, here.
    const checked = sanitizeScopedTree('code', { type: 'element', tagName: 'pre', properties: { dataFolioBlock: 'code' }, children: [raw.code] });
    const codeEl = checked.children[0];
    if (codeEl?.type !== 'element') throw new Error('The highlighted code element was refused by the code scope.');
    markStable(codeEl);
    const rendering: CodeRendering = { code: codeEl, grammar: raw.grammar };
    this.#codeCache.set(key, rendering);
    return rendering;
  }
}

export { BLOCK_ATTRIBUTE };
