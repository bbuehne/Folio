import { describe, expect, it } from 'vitest';
import { MAX_OUTLINE_CHARS, extractOutline, outlineKindFor, withLevels, type OutlineEntry } from '../../../src/outline/extract';

async function entries(text: string, languageId: string): Promise<readonly OutlineEntry[]> {
  const result = await extractOutline(text, languageId);
  if (result.status !== 'ok') throw new Error(`outline status ${result.status}`);
  return result.entries;
}

const brief = (list: readonly OutlineEntry[]): string[] => list.map((e) => `${String(e.depth)}|${String(e.level)}|${e.text}|${String(e.line)}`);

describe('outline: Markdown headings', () => {
  it('lists ATX headings with depth, text and 1-based line', async () => {
    const list = await entries('# One\n\ntext\n\n## Two\n\n###### Six\n', 'markdown');
    expect(brief(list)).toEqual(['1|0|One|1', '2|1|Two|5', '6|2|Six|7']);
    expect(list[0]?.column).toBe(1);
  });

  it('lists setext headings (= is level 1, - is level 2) at the line of the title text', async () => {
    const list = await entries('Title\n=====\n\nSub\n---\n\npara\n', 'markdown');
    expect(brief(list)).toEqual(['1|0|Title|1', '2|1|Sub|4']);
  });

  it('drops the optional closing hashes and surrounding spaces of an ATX heading', async () => {
    const list = await entries('## Closed ##\n\n### Many ###########  \n\n# Hash # inside #\n', 'markdown');
    expect(list.map((e) => e.text)).toEqual(['Closed', 'Many', 'Hash # inside']);
  });

  it('does not list headings inside fenced or indented code, or inside front matter', async () => {
    const source = [
      '---',
      'title: Doc',
      '# not a heading, a YAML comment',
      '---',
      '# Real',
      '',
      '```md',
      '# fenced',
      '```',
      '',
      '~~~',
      '## tilde fenced',
      '~~~',
      '',
      '    # indented code',
      '',
      '## After',
      '',
    ].join('\n');
    const list = await entries(source, 'markdown');
    expect(brief(list)).toEqual(['1|0|Real|5', '2|1|After|17']);
  });

  it('keeps duplicate titles as separate entries in document order', async () => {
    const list = await entries('# Notes\n\n## Same\n\n## Same\n\n# Notes\n', 'markdown');
    expect(brief(list)).toEqual(['1|0|Notes|1', '2|1|Same|3', '2|1|Same|5', '1|0|Notes|7']);
  });

  it('shows the text of inline markup, not the markup', async () => {
    const list = await entries('# A *b* **c** `d` [e](http://x.invalid) ![img alt](i.png) ~~f~~\n', 'markdown');
    expect(list[0]?.text).toBe('A b c d e img alt f');
  });

  it('keeps an empty heading as an entry with empty text', async () => {
    const list = await entries('#\n\n## Next\n', 'markdown');
    expect(brief(list)).toEqual(['1|0||1', '2|1|Next|3']);
  });

  it('counts headings inside blockquotes and lists, as GitHub does', async () => {
    const list = await entries('> ## Quoted\n\n- ### Listed\n', 'markdown');
    expect(brief(list).map((s) => s.split('|').slice(0, 1).concat(s.split('|')[2] ?? ''))).toEqual([
      ['2', 'Quoted'],
      ['3', 'Listed'],
    ]);
  });

  it('reports lines of a CRLF document the same as LF', async () => {
    const lf = await entries('# A\n\n## B\n', 'markdown');
    const crlf = await entries('# A\r\n\r\n## B\r\n', 'markdown');
    expect(brief(crlf)).toEqual(brief(lf));
  });

  it('returns no entries for a document without headings', async () => {
    expect(await entries('just text\n', 'markdown')).toEqual([]);
    expect(await entries('', 'markdown')).toEqual([]);
  });
});

describe('outline: HTML headings', () => {
  it('lists h1 to h6 in document order with their source lines', async () => {
    const source = '<!doctype html>\n<html><body>\n<h1>One</h1>\n<h2>Two</h2>\n<h3>Three</h3>\n<h4>Four</h4>\n<h5>Five</h5>\n<h6>Six</h6>\n</body></html>\n';
    const list = await entries(source, 'html');
    expect(brief(list)).toEqual(['1|0|One|3', '2|1|Two|4', '3|2|Three|5', '4|3|Four|6', '5|4|Five|7', '6|5|Six|8']);
    expect(list[0]?.column).toBe(1);
  });

  it('works on a fragment without html or body and reports the column of the tag', async () => {
    const list = await entries('<div>\n  <h2 id="x">Indented</h2></div>', 'html');
    expect(brief(list)).toEqual(['2|0|Indented|2']);
    expect(list[0]?.column).toBe(3);
  });

  it('flattens inline markup and decodes entities and collapses whitespace in the title', async () => {
    const list = await entries('<h1>  Tom &amp; <em>Jerry</em>\n  <br>and <code>x &lt; y</code> <img alt="pic" src="a.png"> </h1>', 'html');
    expect(list[0]?.text).toBe('Tom & Jerry and x < y pic');
  });

  it('ignores headings in comments, scripts, styles, textareas and templates', async () => {
    const source = [
      '<!-- <h1>commented</h1> -->',
      '<script>const s = "<h1>in script</h1>";</script>',
      '<style>/* <h1>in style</h1> */</style>',
      '<textarea><h1>in textarea</h1></textarea>',
      '<template><h2>in template</h2></template>',
      '<h3>Real</h3>',
    ].join('\n');
    expect(brief(await entries(source, 'html'))).toEqual(['3|0|Real|6']);
  });

  it('finds headings nested in sections, and upper-case tags', async () => {
    const list = await entries('<SECTION><ARTICLE><H2>Deep</H2></ARTICLE></SECTION>', 'html');
    expect(brief(list)).toEqual(['2|0|Deep|1']);
  });

  it('nests by one level when a heading level is skipped', async () => {
    const list = await entries('<h1>A</h1><h3>B</h3><h2>C</h2><h1>D</h1>', 'html');
    expect(brief(list)).toEqual(['1|0|A|1', '3|1|B|1', '2|1|C|1', '1|0|D|1']);
  });
});

describe('outline: kinds and limits', () => {
  it('has no outline for plain text, CSV or LaTeX (owner decision q7)', async () => {
    for (const id of ['plaintext', 'csv', 'tsv', 'latex', 'javascript', 'json', 'unknown']) {
      expect(outlineKindFor(id)).toBeUndefined();
      expect(await extractOutline('# not a heading here\n', id)).toEqual({ status: 'unsupported' });
    }
  });

  it('maps language ids case-insensitively', () => {
    expect(outlineKindFor('Markdown')).toBe('markdown');
    expect(outlineKindFor(' HTML ')).toBe('html');
  });

  it('does not parse a document above the size limit', async () => {
    const result = await extractOutline('x'.repeat(MAX_OUTLINE_CHARS + 1), 'markdown');
    expect(result).toEqual({ status: 'too-large', kind: 'markdown' });
  });

  it('computes levels with an ancestor stack', () => {
    const raw = [1, 2, 4, 3, 2, 1, 3].map((depth, i) => ({ depth, text: String(i), line: i + 1, column: 1 }));
    expect(withLevels(raw).map((e) => e.level)).toEqual([0, 1, 2, 2, 1, 0, 1]);
  });
});
