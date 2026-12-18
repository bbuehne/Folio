/**
 * Heading extraction for the outline panel (folio-y2u.2, ADR 0530, SPEC 5.7).
 *
 * Markdown documents list their mdast headings (the Markdown module decides what a heading is, so setext
 * headings count and headings inside code fences or front matter do not). HTML documents list `h1` to `h6`
 * elements as parsed by parse5 (through hast-util-from-html), so a heading inside a comment, a `<script>` or a
 * `<textarea>` is not listed. LaTeX documents list `\part` to `\subparagraph` (folio-06s.4, ADR 0201; `latex.ts`), with depth 1
 * (`\part`) to 7 (`\subparagraph`).
 *
 * DOM-free and Monaco-free. The Markdown and HTML parsers are loaded on first use (dynamic import), so the page's
 * entry chunk does not carry them. The LaTeX scanner is small and synchronous.
 */
import type { Element, ElementContent, Root as HastRoot } from 'hast';
import { latexHeadings } from './latex';

export type OutlineKind = 'markdown' | 'html' | 'latex';

export interface OutlineEntry {
  /** The heading level as written: 1 to 6 for Markdown and HTML, 1 (`\part`) to 7 (`\subparagraph`) for LaTeX. */
  readonly depth: number;
  /** Nesting level for display: 0 for a top entry, one more per open ancestor. Skipped levels (h1 then h3) nest by one. */
  readonly level: number;
  /** Plain text of the heading, markup removed. Empty for an empty heading. */
  readonly text: string;
  /** 1-based source line of the heading's first character. */
  readonly line: number;
  /** 1-based column of the heading's first character. */
  readonly column: number;
}

export type OutlineResult =
  | { readonly status: 'ok'; readonly kind: OutlineKind; readonly entries: readonly OutlineEntry[] }
  /** The language has no outline (plain text, CSV, code). */
  | { readonly status: 'unsupported' }
  /** The text is above {@link MAX_OUTLINE_CHARS}: the outline is not built (a parse would stall the page). */
  | { readonly status: 'too-large'; readonly kind: OutlineKind }
  | { readonly status: 'failed'; readonly kind: OutlineKind; readonly message: string };

/** Above this many UTF-16 code units the outline is not built. Parsing runs on the page's main thread. */
export const MAX_OUTLINE_CHARS = 2_000_000;

/** Which outline a language id gets, or `undefined` for none. */
export function outlineKindFor(languageId: string): OutlineKind | undefined {
  switch (languageId.trim().toLowerCase()) {
    case 'markdown':
      return 'markdown';
    case 'html':
      return 'html';
    case 'latex':
      return 'latex';
    default:
      return undefined;
  }
}

interface RawHeading {
  readonly depth: number;
  readonly text: string;
  readonly line: number;
  readonly column: number;
}

/** Adds the display `level` with an ancestor stack: a heading nests under the nearest earlier heading with a smaller depth. */
export function withLevels(headings: readonly RawHeading[]): OutlineEntry[] {
  const stack: number[] = [];
  return headings.map((h) => {
    while (stack.length > 0 && (stack[stack.length - 1] ?? 0) >= h.depth) stack.pop();
    const level = stack.length;
    stack.push(h.depth);
    return { ...h, level };
  });
}

export async function extractOutline(text: string, languageId: string): Promise<OutlineResult> {
  const kind = outlineKindFor(languageId);
  if (kind === undefined) return { status: 'unsupported' };
  if (text.length > MAX_OUTLINE_CHARS) return { status: 'too-large', kind };
  try {
    const headings = kind === 'markdown' ? await markdownHeadings(text) : kind === 'html' ? await htmlHeadings(text) : latexHeadings(text);
    return { status: 'ok', kind, entries: withLevels(headings) };
  } catch (e: unknown) {
    return { status: 'failed', kind, message: e instanceof Error ? e.message : String(e) };
  }
}

async function markdownHeadings(text: string): Promise<RawHeading[]> {
  const { parse } = await import('../markdown');
  return parse(text).headings.map((h) => ({ depth: h.depth, text: h.text.trim(), line: h.position.start.line, column: h.position.start.column }));
}

const headingTags: ReadonlyMap<string, number> = new Map([
  ['h1', 1],
  ['h2', 2],
  ['h3', 3],
  ['h4', 4],
  ['h5', 5],
  ['h6', 6],
]);

async function htmlHeadings(text: string): Promise<RawHeading[]> {
  const { fromHtml } = await import('hast-util-from-html');
  // A whole-document parse: a snippet without <html> or <body> still lands in the body, and positions stay source positions.
  const tree = fromHtml(text);
  const found: RawHeading[] = [];
  collect(tree, found);
  return found;
}

function collect(node: HastRoot | Element, found: RawHeading[]): void {
  for (const child of node.children) {
    if (child.type !== 'element') continue;
    const depth = headingTags.get(child.tagName);
    if (depth !== undefined && child.position !== undefined) {
      found.push({ depth, text: headingText(child), line: child.position.start.line, column: child.position.start.column });
    }

    collect(child, found);
  }
}

function headingText(heading: Element): string {
  const parts: string[] = [];
  gather(heading.children, parts);
  return parts.join('').replace(/\s+/g, ' ').trim();
}

function gather(children: readonly ElementContent[], parts: string[]): void {
  for (const child of children) {
    if (child.type === 'text') parts.push(child.value);
    else if (child.type === 'element') {
      if (child.tagName === 'script' || child.tagName === 'style') continue;
      if (child.tagName === 'br' || child.tagName === 'wbr') parts.push(' ');
      else if (child.tagName === 'img') {
        const alt = child.properties['alt'];
        if (typeof alt === 'string') parts.push(alt);
      } else gather(child.children, parts);
    }
  }
}
