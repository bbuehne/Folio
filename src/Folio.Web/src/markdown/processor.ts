// The unified processors behind `parse` and `serialize`: one list of syntax extensions shared by
// both directions, so whatever parses also serializes (ADR 0030, 0210).

import type { Root } from 'mdast';
import { defListFromMarkdown, defListToMarkdown } from 'mdast-util-definition-list';
import { defList } from 'micromark-extension-definition-list';
import remarkFrontmatter from 'remark-frontmatter';
import remarkGfm from 'remark-gfm';
import remarkMath from 'remark-math';
import remarkParse from 'remark-parse';
import remarkStringify, { type Options as StringifyOptions } from 'remark-stringify';
import { type Processor, unified } from 'unified';
import { abbrFromMarkdown, abbrSyntax, abbrToMarkdown } from './syntaxAbbr';
import { markFromMarkdown, markSyntax, markToMarkdown } from './syntaxMark';
import { subSupFromMarkdown, subSupSyntax, subSupToMarkdown } from './syntaxSubSup';

/**
 * The syntax extensions, in the order they are registered. `id` is stable and is what the
 * tests and docs refer to.
 */
export const markdownExtensions = [
  { id: 'gfm', source: 'remark-gfm 4.0.1 (singleTilde: false)' },
  { id: 'frontmatter', source: 'remark-frontmatter 5.0.0 (yaml)' },
  { id: 'math', source: 'remark-math 6.0.0 (parse/serialize only; KaTeX rendering is folio-7aq.6)' },
  { id: 'definition-list', source: 'micromark-extension-definition-list 2.0.2 + mdast-util-definition-list 2.0.1' },
  { id: 'sub-sup', source: 'in-repo syntaxSubSup.ts' },
  { id: 'mark', source: 'in-repo syntaxMark.ts' },
  { id: 'abbr', source: 'in-repo syntaxAbbr.ts' },
] as const;

/** Registers Folio's non-GFM syntax (definition lists, sub/sup, mark, abbreviations). */
function remarkFolioSyntax(this: Processor): undefined {
  const data = this.data();
  (data.micromarkExtensions ??= []).push(defList, subSupSyntax(), markSyntax(), abbrSyntax());
  (data.fromMarkdownExtensions ??= []).push(
    defListFromMarkdown,
    subSupFromMarkdown(),
    markFromMarkdown(),
    abbrFromMarkdown(),
  );
  (data.toMarkdownExtensions ??= []).push(
    defListToMarkdown,
    subSupToMarkdown(),
    markToMarkdown(),
    abbrToMarkdown(),
  );
  return undefined;
}

const parser = unified()
  .use(remarkParse)
  .use(remarkGfm, { singleTilde: false })
  .use(remarkFrontmatter, ['yaml'])
  .use(remarkMath)
  .use(remarkFolioSyntax)
  .freeze();

/** Parse Markdown to mdast. Every node carries `position` (1-based line/column, 0-based offset). */
export function parseMdast(source: string): Root {
  return parser.parse(source);
}

/** remark-stringify options callers may override. */
export type SerializeOptions = StringifyOptions;

/**
 * Defaults chosen to match what agents and GitHub write most often. They only matter for
 * nodes that are serialized; untouched source is never re-serialized (ADR 0030).
 */
const serializeDefaults: SerializeOptions = {
  bullet: '-',
  emphasis: '*',
  strong: '*',
  fence: '`',
  listItemIndent: 'one',
  rule: '-',
};

/** Serialize mdast back to Markdown with the same extensions `parseMdast` understands. */
export function serializeMdast(tree: Root, options?: SerializeOptions): string {
  const processor = unified()
    .use(remarkStringify, { ...serializeDefaults, ...options })
    .use(remarkGfm, { singleTilde: false })
    .use(remarkFrontmatter, ['yaml'])
    .use(remarkMath)
    .use(remarkFolioSyntax);
  return processor.stringify(tree);
}
