// Front matter and headings: the structured data the front-matter panel and the outline use.

import GithubSlugger from 'github-slugger';
import type { Heading as MdastHeading, Root } from 'mdast';
import { toString } from 'mdast-util-to-string';
import type { Position } from 'unist';
import { visit } from 'unist-util-visit';
import { parseDocument } from 'yaml';

/** YAML front matter at the very top of the document (`---` fenced). */
export interface FrontMatter {
  /** The YAML text between the fences, exactly as written. */
  readonly raw: string;
  /**
   * The parsed value (YAML 1.2 core schema: dates stay strings, no custom tags). `undefined` when
   * the YAML has errors or is empty.
   */
  readonly data: unknown;
  /** The first YAML error, or `null` when it parsed. The document still renders either way. */
  readonly error: string | null;
  /** Source range of the whole block, fences included. */
  readonly position: Position;
}

/** One heading, in document order, for the outline (SPEC 5.7) and anchors. */
export interface HeadingInfo {
  /** 1 to 6. */
  readonly depth: number;
  /** Plain text of the heading (markup removed, shortcodes as written). */
  readonly text: string;
  /** GitHub-style slug, unique within the document (`intro`, `intro-1`, ...). */
  readonly slug: string;
  readonly position: Position;
  /** The mdast node, for callers that need more than the summary. */
  readonly node: MdastHeading;
}

/** Aliases allowed before toJS gives up: guards against "billion laughs" style YAML. */
const maxAliasCount = 100;

export function readFrontMatter(tree: Root): FrontMatter | null {
  const first = tree.children[0];
  if (first?.type !== 'yaml' || first.position === undefined) return null;
  const raw = first.value;
  const doc = parseDocument(raw, { prettyErrors: true });
  const firstError = doc.errors[0];
  if (firstError !== undefined) {
    return { raw, data: undefined, error: firstError.message, position: first.position };
  }
  try {
    const data: unknown = doc.toJS({ maxAliasCount });
    return { raw, data: data ?? undefined, error: null, position: first.position };
  } catch (error: unknown) {
    const message = error instanceof Error ? error.message : String(error);
    return { raw, data: undefined, error: message, position: first.position };
  }
}

/**
 * Headings in document order with GitHub-style unique slugs (github-slugger, the library GitHub's
 * own slug rules are ported in). Headings inside blockquotes, lists and alerts count too, as on
 * GitHub.
 */
export function collectHeadings(tree: Root): HeadingInfo[] {
  const slugger = new GithubSlugger();
  const headings: HeadingInfo[] = [];
  visit(tree, 'heading', (node) => {
    if (node.position === undefined) return;
    const text = toString(node);
    headings.push({ depth: node.depth, text, slug: slugger.slug(text), position: node.position, node });
  });
  return headings;
}
