// Public API of the isolated Markdown module (ARCHITECTURE 3.1, ADR 0030, 0210-0213).
// Pure functions: no DOM, no Monaco, no bridge. Safe to run in a Web Worker.

import type { Root as HastRoot } from 'hast';
import { toHtml as hastToHtmlString } from 'hast-util-to-html';
import type { Root } from 'mdast';
import { type FrontMatter, type HeadingInfo, collectHeadings, readFrontMatter } from './outline';
import { type SerializeOptions, parseMdast, serializeMdast } from './processor';
import { type RenderOptions, toHast } from './toHast';

export type { AbbrDefinition, Mark, Subscript, Superscript } from './nodes';
export type { FrontMatter, HeadingInfo } from './outline';
export type { SerializeOptions } from './processor';
export { markdownExtensions } from './processor';
export type { AlertType, HastTransform, RawHtmlPolicy, RenderOptions } from './toHast';
export { addSourcePositions, alertTypes, toHast } from './toHast';
export type { TaskRefusal, TaskToggleEdit, TaskTogglePlan } from './tasks';
export { addTaskMarkers, planTaskToggle, taskMarkerOffset } from './tasks';

/** Result of {@link parse}. */
export interface ParseResult {
  /**
   * mdast. Every node has `position` with 1-based `line`/`column` and a 0-based `offset` in
   * UTF-16 code units into exactly the string passed to `parse` (CRLF counts as two).
   */
  readonly tree: Root;
  /** YAML front matter, or `null` when the document has none. Never rendered as body text. */
  readonly frontMatter: FrontMatter | null;
  /** Headings in document order with unique GitHub-style slugs (the outline). */
  readonly headings: readonly HeadingInfo[];
}

/** Parse Markdown (CommonMark + GFM + Folio extensions) into mdast plus front matter and headings. */
export function parse(source: string): ParseResult {
  const tree = parseMdast(source);
  return { tree, frontMatter: readFrontMatter(tree), headings: collectHeadings(tree) };
}

/**
 * hast -> HTML string. Raw HTML nodes are emitted verbatim only when `rawHtml: 'keep'`;
 * otherwise any `raw` node is escaped as text. Output under `'keep'` is unsanitized.
 */
export function hastToHtml(tree: HastRoot, options: Pick<RenderOptions, 'rawHtml'> = {}): string {
  return hastToHtmlString(tree, { allowDangerousHtml: options.rawHtml === 'keep' });
}

/** Convenience: Markdown source -> HTML string (parse, toHast, hastToHtml) with the same options. */
export function renderToHtml(source: string, options: RenderOptions = {}): string {
  return hastToHtml(toHast(parse(source).tree, options), options);
}

/**
 * mdast -> Markdown. Not lossless (ADR 0030): use it for the nodes an edit changed and splice
 * the result into the source by `position.start.offset..position.end.offset`, never for a whole file.
 */
export function serialize(tree: Root, options?: SerializeOptions): string {
  return serializeMdast(tree, options);
}
