import { describe, expect, it } from 'vitest';
import { parse } from '../../../src/markdown';
import { findAll, html, readFixture } from './helpers';

describe('CommonMark + GFM', () => {
  it('renders tables with column alignment', () => {
    const output = html('| L | C | R | N |\n|:--|:-:|--:|---|\n| a | b | c | d |\n');
    expect(output).toContain('<th align="left">L</th>');
    expect(output).toContain('<th align="center">C</th>');
    expect(output).toContain('<th align="right">R</th>');
    expect(output).toContain('<th>N</th>');
    expect(output).toContain('<td align="right">c</td>');
  });

  it('renders the table fixture: escaped pipes, short rows', () => {
    const output = html(readFixture('gfm-tables.md'));
    expect(output).toContain('<td>Title | with pipe</td>');
    expect(output).toContain('<td><del>strike</del></td>');
    expect((output.match(/<table>/g) ?? []).length).toBe(3);
  });

  it('parses task lists with checked state and per-item source positions', () => {
    const source = readFixture('task-lists.md');
    const { tree } = parse(source);
    const tasks = findAll(tree, 'listItem').filter((item) => typeof item.checked === 'boolean');
    expect(tasks.map((t) => t.checked)).toEqual([false, true, true, false, true, false, false, true, false, true]);
    const first = tasks[0];
    expect(source.slice(first?.position?.start.offset, first?.position?.end.offset)).toBe('- [ ] Unchecked item');
    const output = html(source);
    expect(output).toContain('<li class="task-list-item"><input type="checkbox" disabled> Unchecked item</li>');
    expect(output).toContain('<li class="task-list-item"><input type="checkbox" checked disabled> Checked with capital X</li>');
    expect(output).toContain('<li>Not a task item</li>');
    expect(output).toContain('Not tasks: [ ] inline text, and -[ ] without a space.');
  });

  it('renders ~~strikethrough~~ but not ~single~ as strikethrough', () => {
    expect(html('~~gone~~')).toBe('<p><del>gone</del></p>');
    expect(html('~one~')).toBe('<p><sub>one</sub></p>');
  });

  it('links bare URLs, www. and email addresses (GFM autolinks)', () => {
    const output = html('See https://example.com, www.example.org and me@example.net or <https://x.test>.');
    expect(output).toContain('<a href="https://example.com">https://example.com</a>');
    expect(output).toContain('<a href="http://www.example.org">www.example.org</a>');
    expect(output).toContain('<a href="mailto:me@example.net">me@example.net</a>');
    expect(output).toContain('<a href="https://x.test">https://x.test</a>');
  });

  it('renders footnotes with references, back links and multi-paragraph bodies', () => {
    const output = html(readFixture('footnotes.md'));
    expect(output).toContain('<a href="#user-content-fn-1" id="user-content-fnref-1" data-footnote-ref');
    expect(output).toContain('id="user-content-fnref-1-2"');
    expect(output).toContain('<section data-footnotes class="footnotes">');
    expect(output).toContain('This second paragraph is indented under the footnote.');
    expect(output).toContain('<code>code inside a footnote\n</code>');
  });

  it('parses math so other syntax does not touch it (rendering is folio-7aq.6)', () => {
    const { tree } = parse('$x^2^$ and $H~2~O$\n\n$$\na==b\n$$\n');
    expect(findAll(tree, 'inlineMath').map((n) => n.value)).toEqual(['x^2^', 'H~2~O']);
    expect(findAll(tree, 'math').map((n) => n.value)).toEqual(['a==b']);
    expect(findAll(tree, 'superscript')).toHaveLength(0);
    expect(findAll(tree, 'subscript')).toHaveLength(0);
    expect(findAll(tree, 'mark')).toHaveLength(0);
  });
});

describe('subscript and superscript', () => {
  it('renders the fixture syntax', () => {
    expect(html('Water is H~2~O. E = mc^2^. Also x^10^ and CO~2~.')).toBe(
      '<p>Water is H<sub>2</sub>O. E = mc<sup>2</sup>. Also x<sup>10</sup> and CO<sub>2</sub>.</p>',
    );
  });

  it.each([
    ['~5 ms to ~10 ms', 'space after opener'],
    ['~a b~', 'space inside'],
    ['a ^ b ^ c', 'spaced carets'],
    ['~~', 'empty'],
    ['^^', 'empty caret'],
    ['x~\ny~', 'line ending inside'],
    ['~a~~', 'closer followed by another marker'],
  ])('leaves %j literal (%s)', (source) => {
    const { tree } = parse(source);
    expect(findAll(tree, 'subscript')).toHaveLength(0);
    expect(findAll(tree, 'superscript')).toHaveLength(0);
  });

  it('supports backslash escapes inside and escaped markers outside', () => {
    expect(html('~a\\~b~')).toBe('<p><sub>a~b</sub></p>');
    expect(html('x\\~2\\~')).toBe('<p>x~2~</p>');
    expect(html('x\\^2\\^')).toBe('<p>x^2^</p>');
  });

  it('does not take the caret of a footnote reference', () => {
    const { tree } = parse('Text[^1] more^2^.\n\n[^1]: note\n');
    expect(findAll(tree, 'footnoteReference')).toHaveLength(1);
    expect(findAll(tree, 'superscript')).toHaveLength(1);
  });

  it('carries positions on the nodes', () => {
    const source = 'H~2~O';
    const [node] = findAll(parse(source).tree, 'subscript');
    expect(source.slice(node?.position?.start.offset, node?.position?.end.offset)).toBe('~2~');
  });
});

describe('highlight', () => {
  it('renders ==text== including nested markup', () => {
    expect(html('This is ==highlighted text== here.')).toBe('<p>This is <mark>highlighted text</mark> here.</p>');
    expect(html('==**bold** and `code`==')).toBe('<p><mark><strong>bold</strong> and <code>code</code></mark></p>');
  });

  it.each(['a == b', '=== not mark ===', '=single=', '== spaced =='])('leaves %j literal', (source) => {
    expect(findAll(parse(source).tree, 'mark')).toHaveLength(0);
  });

  it('does not break setext headings', () => {
    expect(html('Title\n=====')).toBe('<h1 id="user-content-title">Title</h1>');
  });
});

describe('definition lists', () => {
  it('renders terms with one or more definitions', () => {
    const output = html('Term One\n: Definition of term one.\n\nTerm Two\n: First.\n: Second.\n');
    expect(output).toBe(
      '<dl>\n<dt>Term One</dt>\n<dd>Definition of term one.\n</dd>\n<dt>Term Two</dt>\n<dd>First.\n</dd>\n<dd>Second.\n</dd>\n</dl>',
    );
  });

  it('positions each term and description', () => {
    const source = 'Term\n: Def\n';
    const { tree } = parse(source);
    const [term] = findAll(tree, 'defListTerm');
    expect(term?.position?.start.line).toBe(1);
    const [description] = findAll(tree, 'defListDescription');
    expect(description?.position?.start.line).toBe(2);
  });
});

describe('abbreviations', () => {
  it('wraps whole-word occurrences in <abbr title> and renders no definition text', () => {
    const output = html('The HTML spec by the W3C. HTMLX is not one.\n\n*[HTML]: Hyper Text Markup Language\n*[W3C]: World Wide Web Consortium\n');
    expect(output).toBe(
      '<p>The <abbr title="Hyper Text Markup Language">HTML</abbr> spec by the <abbr title="World Wide Web Consortium">W3C</abbr>. HTMLX is not one.</p>',
    );
  });

  it('parses definitions as nodes with label and value', () => {
    const { tree } = parse('x\n\n*[A\\]B]:   spaced value  \n*[E]:\n');
    expect(findAll(tree, 'abbrDefinition').map((d) => [d.label, d.value])).toEqual([
      ['A]B', 'spaced value'],
      ['E', ''],
    ]);
  });

  it('uses the first definition of a label', () => {
    expect(html('CSS\n\n*[CSS]: first\n\n*[CSS]: second\n')).toContain('<abbr title="first">CSS</abbr>');
  });

  it('does not interrupt a paragraph (like link reference definitions)', () => {
    const { tree } = parse('Some text.\n*[HTML]: not a definition\n');
    expect(findAll(tree, 'abbrDefinition')).toHaveLength(0);
  });

  it('never touches code, and abbreviations work in headings', () => {
    const output = html('# HTML\n\n`HTML` and\n\n```\nHTML\n```\n\n*[HTML]: Hyper\n');
    expect(output).toContain('<h1 id="user-content-html"><abbr title="Hyper">HTML</abbr></h1>');
    expect(output).toContain('<code>HTML</code>');
    expect(output).toContain('<pre><code>HTML\n</code></pre>');
  });

  it('is not confused with a list item or thematic break', () => {
    const { tree } = parse('* item\n\n***\n\n*[A]: a\n');
    expect(findAll(tree, 'list')).toHaveLength(1);
    expect(findAll(tree, 'thematicBreak')).toHaveLength(1);
    expect(findAll(tree, 'abbrDefinition')).toHaveLength(1);
  });
});

describe('emoji shortcodes', () => {
  it('replaces known shortcodes and keeps unknown ones', () => {
    expect(html(':smile: :rocket: :+1: :tada: :warning: :heart: and :notanemoji:')).toBe(
      '<p>😄 🚀 👍 🎉 ⚠️ ❤️ and :notanemoji:</p>',
    );
  });

  it('leaves shortcodes in code alone and keeps them in the mdast', () => {
    const source = '`:smile:` :smile:\n\n```\n:smile:\n```\n';
    expect(html(source)).toBe('<p><code>:smile:</code> 😄</p>\n<pre><code>:smile:\n</code></pre>');
    expect(findAll(parse(source).tree, 'text').map((t) => t.value)).toContain(' :smile:');
  });
});

describe('GitHub alerts', () => {
  it.each(['NOTE', 'TIP', 'IMPORTANT', 'WARNING', 'CAUTION'])('renders > [!%s] as an alert', (type) => {
    const lower = type.toLowerCase();
    const title = type.charAt(0) + type.slice(1).toLowerCase();
    expect(html(`> [!${type}]\n> Body text.`)).toBe(
      `<div class="markdown-alert markdown-alert-${lower}">\n<p class="markdown-alert-title">${title}</p><p>Body text.</p>\n</div>`,
    );
  });

  it('accepts lower case markers and a blank line after the marker', () => {
    expect(html('> [!warning]\n>\n> body')).toBe(
      '<div class="markdown-alert markdown-alert-warning">\n<p class="markdown-alert-title">Warning</p>\n<p>body</p>\n</div>',
    );
  });

  it.each([
    ['> Not an alert.', 'plain quote'],
    ['> [!NOTE] same line', 'text after the marker on its line'],
    ['> [!NOTE] **bold**', 'markup after the marker on its line'],
    ['> [!UNKNOWN]\n> x', 'unknown type'],
    ['- > [!NOTE]\n  > nested', 'not top level'],
  ])('keeps %j a blockquote (%s)', (source) => {
    const output = html(source);
    expect(output).toContain('<blockquote>');
    expect(output).not.toContain('markdown-alert');
  });

  it('renders the alerts fixture: five types, rich content, the plain quote', () => {
    const output = html(readFixture('alerts.md'));
    for (const type of ['note', 'tip', 'important', 'warning', 'caution']) {
      expect(output).toContain(`markdown-alert-${type}"`);
    }
    expect((output.match(/markdown-alert-note"/g) ?? []).length).toBe(2);
    expect(output).toContain('<blockquote>\n<p>Not an alert. Just a quote.</p>\n</blockquote>');
    expect(output).toContain('<p>Contains <strong>bold</strong>, <code>code</code>');
    expect(output).toContain('<li>one</li>');
    expect(output).not.toContain('[!');
  });
});

describe('the combined fixture', () => {
  it('renders every construct of emoji-deflist-subsup-mark-abbr.md', () => {
    const output = html(readFixture('emoji-deflist-subsup-mark-abbr.md'));
    expect(output).toContain('<p>😄 🚀 👍 🎉 ⚠️ ❤️ and an unknown :notanemoji:</p>');
    expect(output).toContain('<dt>Term Two</dt>\n<dd>First definition of term two.\n</dd>\n<dd>Second definition of term two.\n</dd>');
    expect(output).toContain('H<sub>2</sub>O');
    expect(output).toContain('mc<sup>2</sup>');
    expect(output).toContain('<mark>highlighted text</mark>');
    expect(output).toContain('<abbr title="Hyper Text Markup Language">HTML</abbr>');
    expect(output).toContain('<abbr title="World Wide Web Consortium">W3C</abbr>');
    expect(output).toContain('<abbr title="Cascading Style Sheets">CSS</abbr>');
    expect(output).not.toContain('*[');
  });
});
