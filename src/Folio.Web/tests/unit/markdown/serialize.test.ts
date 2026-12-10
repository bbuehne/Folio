// serialize() is not lossless (ADR 0030). These tests pin down (1) the constructs that round-trip
// byte for byte, (2) the known normalizations, written out, and (3) the WYSIWYG splice rule:
// serialize only a changed block and replace exactly its source range; every other byte stays.

import type { Root, RootContent } from 'mdast';
import { describe, expect, it } from 'vitest';
import { parse, serialize } from '../../../src/markdown';
import { findAll, fixtureNames, readFixture, withoutPositions } from './helpers';

const roundTrip = (source: string): string => serialize(parse(source).tree);

describe('byte-identical round trip per construct', () => {
  it.each([
    ['heading', '# Title\n'],
    ['paragraph with emphasis', 'Some *em*, **strong** and `code`.\n'],
    ['link and image', '[a](https://x.test "t") ![b](img.png)\n'],
    ['fenced code', '```js\nconst a = 1;\n```\n'],
    ['bullet list', '- one\n- two\n'],
    ['ordered list', '1. one\n2. two\n'],
    ['task list', '- [ ] open\n- [x] done\n'],
    ['nested list', '- a\n  - b\n'],
    ['blockquote', '> quoted\n'],
    ['thematic break', '---\n'],
    ['strikethrough', '~~gone~~\n'],
    ['table (already padded and aligned)', '| a  |  b |\n| :- | -: |\n| 1  |  2 |\n'],
    ['footnote', 'Text[^1]\n\n[^1]: Note.\n'],
    ['front matter', '---\ntitle: x\n---\n\n# Body\n'],
    ['math', 'Inline $a^2$.\n\n$$\nx\n$$\n'],
    ['subscript and superscript', 'H~2~O and x^2^\n'],
    ['highlight', 'This is ==marked *em*== text.\n'],
    ['abbreviation definitions', 'HTML\n\n*[HTML]: Hyper Text\n*[CSS]:\n'],
    ['emoji shortcodes (kept as text)', ':smile: :rocket:\n'],
    ['escaped tilde', 'x\\~2\\~\n'],
  ])('%s', (_name, source) => {
    expect(roundTrip(source)).toBe(source);
  });
});

describe('known normalizations (documented in ADR 0030 / 0210)', () => {
  it.each([
    ['* star bullets become -', '* a\n* b\n', '- a\n- b\n'],
    ['_underscore emphasis becomes *', '_a_ __b__\n', '*a* **b**\n'],
    ['setext headings become ATX', 'Title\n=====\n', '# Title\n'],
    ['*** rule becomes ---', '***\n', '---\n'],
    ['~~~ fences become ```', '~~~\ncode\n~~~\n', '```\ncode\n```\n'],
    ['trailing-space hard break becomes backslash', 'a  \nb\n', 'a\\\nb\n'],
    ['bare URL autolink gets angle brackets', 'https://x.test\n', '<https://x.test>\n'],
    ['table cells are padded and aligned', '|a|b|\n|-|-|\n|1|2|\n', '| a | b |\n| - | - |\n| 1 | 2 |\n'],
    ['definition text is indented to 4 columns', 'Term\n: def\n', 'Term\n:   def\n'],
    ['alert marker bracket is escaped (still an alert in Folio)', '> [!NOTE]\n> x\n', '> \\[!NOTE]\n> x\n'],
    ['a literal caret before text is escaped', 'a^b\n', 'a\\^b\n'],
    ['a literal == is escaped', 'a==b\n', 'a\\==b\n'],
    ['spaced abbreviation definition value is trimmed', '*[A]:    x  \n', '*[A]: x\n'],
  ])('%s', (_name, source, expected) => {
    expect(roundTrip(source)).toBe(expected);
    // A normalization never changes meaning: the re-parsed tree has the same structure.
    expect(withoutPositions(parse(expected).tree)).toEqual(withoutPositions(parse(source).tree));
  });
});

describe('fixtures keep their structure through serialize', () => {
  it.each(fixtureNames())('%s', (name) => {
    const { tree } = parse(readFixture(name));
    const again = parse(serialize(tree)).tree;
    expect(withoutPositions(again)).toEqual(withoutPositions(tree));
  });
});

describe('WYSIWYG splice rule (ADR 0030)', () => {
  /** Serialize one top-level block and splice it into the source by its offsets. */
  function spliceBlock(source: string, block: RootContent): string {
    const start = block.position?.start.offset;
    const end = block.position?.end.offset;
    if (start === undefined || end === undefined) throw new Error('block without offsets');
    const single: Root = { type: 'root', children: [block] };
    const text = serialize(single).replace(/\n$/, '');
    return source.slice(0, start) + text + source.slice(end);
  }

  it('changes only the edited block; every other byte (CRLF, odd markers) is kept', () => {
    const source = '* star list\r\n* kept as is\r\n\r\nSome _old_ text.\r\n\r\nTitle\r\n=====\r\n';
    const { tree } = parse(source);
    const paragraph = tree.children[1];
    if (paragraph?.type !== 'paragraph') throw new Error('expected a paragraph');
    const [emphasis] = findAll({ type: 'root', children: [paragraph] }, 'emphasis');
    const word = emphasis?.children[0];
    if (word?.type !== 'text') throw new Error('expected text');
    word.value = 'new';

    const result = spliceBlock(source, paragraph);
    expect(result).toBe('* star list\r\n* kept as is\r\n\r\nSome *new* text.\r\n\r\nTitle\r\n=====\r\n');
  });

  it('toggles a task item through the same splice', () => {
    const source = readFixture('task-lists.md');
    const { tree } = parse(source);
    const list = tree.children.find((child) => child.type === 'list');
    const item = list?.type === 'list' ? list.children[0] : undefined;
    if (!item) throw new Error('expected a task item');
    item.checked = true;
    const result = spliceBlock(source, item);
    const before = item.position?.start.offset ?? 0;
    expect(result.slice(0, before)).toBe(source.slice(0, before));
    expect(result.slice(before, before + 20)).toBe('- [x] Unchecked item');
    expect(result.slice(before + 20)).toBe(source.slice(before + 20));
  });
});
