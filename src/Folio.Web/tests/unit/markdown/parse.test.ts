import { describe, expect, it } from 'vitest';
import { hastToHtml, markdownExtensions, parse, renderToHtml, toHast } from '../../../src/markdown';
import { findAll, fixtureNames, readFixture } from './helpers';

describe('fixtures', () => {
  const names = fixtureNames();

  it('finds the fixture corpus', () => {
    expect(names).toContain('kitchen-sink.md');
    expect(names).toContain('emoji-deflist-subsup-mark-abbr.md');
    expect(names.length).toBeGreaterThanOrEqual(15);
  });

  it.each(names)('%s parses and renders without throwing', (name) => {
    const source = readFixture(name);
    const result = parse(source);
    expect(result.tree.type).toBe('root');
    expect(result.tree.position?.end.offset).toBe(source.length);
    const output = renderToHtml(source);
    expect(output.length).toBeGreaterThan(0);
    expect(hastToHtml(toHast(result.tree, { rawHtml: 'keep' }), { rawHtml: 'keep' }).length).toBeGreaterThan(0);
  });
});

describe('source positions', () => {
  it('puts 1-based line/column and 0-based offsets on every node', () => {
    const source = '# Title\n\nSome *text* here.\n';
    const { tree } = parse(source);
    const [heading] = findAll(tree, 'heading');
    expect(heading?.position).toEqual({
      start: { line: 1, column: 1, offset: 0 },
      end: { line: 1, column: 8, offset: 7 },
    });
    const [emphasis] = findAll(tree, 'emphasis');
    expect(emphasis?.position?.start).toEqual({ line: 3, column: 6, offset: 14 });
    expect(source.slice(emphasis?.position?.start.offset, emphasis?.position?.end.offset)).toBe('*text*');
  });

  it('counts offsets in UTF-16 code units of the exact input, CRLF as two', () => {
    const source = '# A\r\n\r\nPara 😀 two\r\n';
    const { tree } = parse(source);
    const [paragraph] = findAll(tree, 'paragraph');
    expect(paragraph?.position?.start).toEqual({ line: 3, column: 1, offset: 7 });
    expect(source.slice(paragraph?.position?.start.offset, paragraph?.position?.end.offset)).toBe('Para 😀 two');
  });

  it('keeps lines absolute when the document has front matter', () => {
    const { tree } = parse('---\na: 1\n---\n\n# After\n');
    expect(findAll(tree, 'heading')[0]?.position?.start.line).toBe(5);
  });
});

describe('front matter', () => {
  it('exposes YAML front matter as structured data and does not render it', () => {
    const source = readFixture('front-matter.md');
    const { frontMatter } = parse(source);
    expect(frontMatter?.error).toBeNull();
    expect(frontMatter?.data).toEqual({
      title: 'Front matter sample',
      author: 'Fixture Author',
      date: '2026-12-09', // YAML 1.2 core schema: dates stay strings
      tags: ['folio', 'fixture', 'metadata'],
      draft: false,
      nested: { key: 'value', list: ['one', 'two'] },
    });
    expect(frontMatter?.raw.startsWith('title: Front matter sample\n')).toBe(true);
    expect(frontMatter?.position.start.line).toBe(1);
    expect(frontMatter?.position.end.line).toBe(12);
    const output = renderToHtml(source);
    expect(output).not.toContain('Fixture Author');
    expect(output).toContain('<hr');
  });

  it('is null when there is none, and a later --- is a thematic break', () => {
    const { frontMatter, tree } = parse('# Doc\n\n---\ntitle: no\n---\n');
    expect(frontMatter).toBeNull();
    expect(findAll(tree, 'thematicBreak')).toHaveLength(1);
  });

  it('reports invalid YAML without failing the parse', () => {
    const { frontMatter, headings } = parse('---\ntitle: [unclosed\n---\n\n# Body\n');
    expect(frontMatter?.data).toBeUndefined();
    expect(frontMatter?.error).toMatch(/\S/);
    expect(frontMatter?.raw).toBe('title: [unclosed');
    expect(headings.map((h) => h.text)).toEqual(['Body']);
  });

  it('refuses alias bombs instead of expanding them', () => {
    const bomb = [
      '---',
      'a: &a ["x","x","x","x","x","x","x","x","x","x"]',
      'b: &b [*a,*a,*a,*a,*a,*a,*a,*a,*a,*a]',
      'c: &c [*b,*b,*b,*b,*b,*b,*b,*b,*b,*b]',
      'd: &d [*c,*c,*c,*c,*c,*c,*c,*c,*c,*c]',
      'e: [*d,*d,*d,*d,*d,*d,*d,*d,*d,*d]',
      '---',
      '',
    ].join('\n');
    const { frontMatter } = parse(bomb);
    expect(frontMatter?.data).toBeUndefined();
    expect(frontMatter?.error).toMatch(/alias/i);
  });

  it('gives undefined data for empty front matter', () => {
    const { frontMatter } = parse('---\n---\n\nBody\n');
    expect(frontMatter?.error).toBeNull();
    expect(frontMatter?.data).toBeUndefined();
  });
});

describe('headings and slugs', () => {
  it('lists headings in order with GitHub-style unique slugs', () => {
    const { headings } = parse(readFixture('headings-outline.md'));
    expect(headings.map((h) => [h.depth, h.slug])).toEqual([
      [1, 'title-level-1'],
      [2, 'section-a'],
      [3, 'subsection-a1'],
      [4, 'deep-heading-level-4'],
      [5, 'level-5'],
      [6, 'level-6'],
      [3, 'subsection-a2'],
      [2, 'section-b'],
      [3, 'subsection-b1'],
      [2, 'section-b-1'],
      [2, 'heading-with-code-and-bold-and-link'],
      [2, 'punctuation-quotes-parens--ampersand'],
      [2, '日本語の見出し'],
      [2, 'setext-heading-level-1'],
      [2, 'setext-heading-level-2'],
      [1, 'final-h1'],
    ]);
    expect(headings[10]?.text).toBe('Heading with code and bold and link');
  });

  it('gives each heading element the prefixed slug as id', () => {
    const output = renderToHtml('# Intro\n\n# Intro\n', { sourcePositions: false });
    expect(output).toBe('<h1 id="user-content-intro">Intro</h1>\n<h1 id="user-content-intro-1">Intro</h1>');
    expect(renderToHtml('## A b', { idPrefix: '', sourcePositions: false })).toBe('<h2 id="a-b">A b</h2>');
  });

  it('counts headings inside containers, as GitHub does', () => {
    const { headings } = parse('> # Quoted\n\n- # Listed\n');
    expect(headings.map((h) => h.slug)).toEqual(['quoted', 'listed']);
  });

  it('keeps emoji shortcodes in slugs (GitHub: "Ship :rocket:" -> ship-rocket)', () => {
    expect(parse('# Ship :rocket:').headings[0]?.slug).toBe('ship-rocket');
  });
});

describe('extension list', () => {
  it('names every syntax extension the module registers', () => {
    expect(markdownExtensions.map((e) => e.id)).toEqual([
      'gfm',
      'frontmatter',
      'math',
      'definition-list',
      'sub-sup',
      'mark',
      'abbr',
    ]);
  });
});
