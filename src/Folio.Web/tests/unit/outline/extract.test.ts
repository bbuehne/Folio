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
  it('has no outline for plain text, CSV or code', async () => {
    for (const id of ['plaintext', 'csv', 'tsv', 'javascript', 'json', 'unknown']) {
      expect(outlineKindFor(id)).toBeUndefined();
      expect(await extractOutline('# not a heading here\n', id)).toEqual({ status: 'unsupported' });
    }
  });

  it('maps language ids case-insensitively', () => {
    expect(outlineKindFor('Markdown')).toBe('markdown');
    expect(outlineKindFor(' HTML ')).toBe('html');
    expect(outlineKindFor('LaTeX')).toBe('latex');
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

describe('outline: LaTeX sections (folio-06s.4)', () => {
  it('lists the seven sectioning commands with depth, nesting level and the line and column of the backslash', async () => {
    const source = [
      '\\documentclass{book}',
      '\\begin{document}',
      '\\part{P}',
      '\\chapter{C}',
      '  \\section{S}',
      '\\subsection{SS}',
      '\\subsubsection{SSS}',
      '\\paragraph{Pa}',
      '\\subparagraph{Sp}',
      '\\chapter{C2}',
      '\\end{document}',
      '',
    ].join('\n');
    const list = await entries(source, 'latex');
    expect(brief(list)).toEqual(['1|0|P|3', '2|1|C|4', '3|2|S|5', '4|3|SS|6', '5|4|SSS|7', '6|5|Pa|8', '7|6|Sp|9', '2|1|C2|10']);
    expect(list[2]?.column).toBe(3);
  });

  it('nests by one when a level is skipped (article: section then subsubsection)', async () => {
    const list = await entries('\\section{A}\n\\subsubsection{B}\n\\subsection{C}\n\\section{D}\n', 'latex');
    expect(brief(list)).toEqual(['3|0|A|1', '5|1|B|2', '4|1|C|3', '3|0|D|4']);
  });

  it('lists starred forms', async () => {
    const list = await entries('\\chapter*{Preface}\n\\section*{Thanks}\n', 'latex');
    expect(brief(list)).toEqual(['2|0|Preface|1', '3|1|Thanks|2']);
  });

  it('shows the long title of \\section[short]{long}, including a bracket inside braces', async () => {
    const list = await entries('\\section[Short]{The long title}\n\\subsection*[a]{b}\n\\section[x{]}y]{Odd}\n', 'latex');
    expect(list.map((e) => e.text)).toEqual(['The long title', 'b', 'Odd']);
  });

  it('accepts spaces and a line break between the command and its title', async () => {
    const list = await entries('\\section {Spaced}\n\\section\n  {Broken}\n\\section{Two\nlines}\n', 'latex');
    expect(brief(list)).toEqual(['3|0|Spaced|1', '3|0|Broken|2', '3|0|Two lines|4']);
  });

  it('ignores commented-out lines but not an escaped percent sign', async () => {
    const source = [
      '% \\section{Hidden}',
      '   %\\section{Hidden too}',
      '\\section{Fifty\\% off} % \\section{trailing}',
      '\\section{Real}',
      '',
    ].join('\n');
    const list = await entries(source, 'latex');
    expect(brief(list)).toEqual(['3|0|Fifty% off|3', '3|0|Real|4']);
  });

  it('ignores a comment inside a multi-line title', async () => {
    const list = await entries('\\section{One % note }\n two}\n', 'latex');
    expect(brief(list)).toEqual(['3|0|One two|1']);
  });

  it('ignores verbatim, verbatim*, lstlisting, minted, comment and \\verb', async () => {
    const source = [
      '\\begin{verbatim}',
      '\\section{in verbatim}',
      '\\end{verbatim}',
      '\\begin{lstlisting}[language=TeX]',
      '\\section{in listing}',
      '\\end{lstlisting}',
      '\\begin{minted}{latex}',
      '\\section{in minted}',
      '\\end{minted}',
      '\\begin{comment}',
      '\\section{in comment env}',
      '\\end{comment}',
      '\\begin{verbatim*}',
      '\\section{starred verbatim}',
      '\\end{verbatim*}',
      'text \\verb|\\section{inline}| more',
      '\\section{After}',
      '',
    ].join('\n');
    expect(brief(await entries(source, 'latex'))).toEqual(['3|0|After|17']);
  });

  it('keeps a % inside verbatim from starting a comment, and lists what follows an unclosed-looking line', async () => {
    const list = await entries('\\begin{verbatim}\n100% sure\n\\end{verbatim}\n\\section{Next}\n', 'latex');
    expect(brief(list)).toEqual(['3|0|Next|4']);
  });

  it('ignores a \\section inside \\newcommand, \\renewcommand, \\def and \\newenvironment bodies', async () => {
    const source = [
      '\\newcommand{\\mysec}[1]{\\section{#1}}',
      '\\renewcommand\\foo[2][x]{\\subsection{#2}}',
      '\\providecommand*{\\bar}{%',
      '  \\section{multi}',
      '}',
      '\\def\\baz#1#2{\\section{#1 {nested} #2}}',
      '\\newenvironment{env}{\\section{begin}}{\\section{end}}',
      '\\NewDocumentCommand{\\qux}{m}{\\section{#1}}',
      '\\section{Real}',
      '',
    ].join('\n');
    expect(brief(await entries(source, 'latex'))).toEqual(['3|0|Real|9']);
  });

  it('does not take a line break or an escaped backslash for a command', async () => {
    const list = await entries('a \\\\section{not one}\n\\section{one}\n\\sectionmark{no}\n\\sectionx{no}\n', 'latex');
    expect(brief(list)).toEqual(['3|0|one|2']);
  });

  it('shows readable text for nested braces and simple inline commands', async () => {
    const source = [
      '\\section{A \\emph{b} \\textbf{c {d}} e}',
      '\\section{Energy $E=mc^2$ and \\(x\\)}',
      '\\section{Fish \\& chips, 50\\%, a\\_b \\#1}',
      '\\section{\\LaTeX{} and \\TeX\\ done~now}',
      '\\section{Titled\\label{sec:t}\\footnote{note}}',
      '\\section{\\texorpdfstring{Math $x$}{x} \\textcolor[rgb]{1,0,0}{red}}',
      '\\section{}',
      '',
    ].join('\n');
    const list = await entries(source, 'latex');
    expect(list.map((e) => e.text)).toEqual([
      'A b c d e',
      'Energy E=mc^2 and x',
      'Fish & chips, 50%, a_b #1',
      'LaTeX and TeX done now',
      'Titled',
      'x red',
      '',
    ]);
  });

  it('skips a sectioning command without a title group or with an unclosed one', async () => {
    const list = await entries('\\section\n\\subsection{open\n', 'latex');
    expect(list).toEqual([]);
  });

  it('keeps line numbers with CRLF line ends and a BOM-less first line', async () => {
    const list = await entries('\\section{A}\r\n\r\n\\subsection{B}\r\n', 'latex');
    expect(brief(list)).toEqual(['3|0|A|1', '4|1|B|3']);
  });

  it('reads a very large document well inside the budget the Markdown outline gets', async () => {
    const block = ['\\section{Heading}', 'Some text with a % comment and \\emph{markup} in it.', '\\begin{verbatim}', '\\section{x}', '\\end{verbatim}', '\\newcommand{\\a}{\\section{b}}', ''].join('\n');
    const text = block.repeat(Math.ceil(1_500_000 / block.length));
    const started = performance.now();
    const list = await entries(text, 'latex');
    const elapsed = performance.now() - started;
    expect(list.length).toBe(Math.ceil(1_500_000 / block.length));
    expect(elapsed).toBeLessThan(2000);
  });

  it('is above the size limit like the other kinds', async () => {
    expect(await extractOutline('x'.repeat(MAX_OUTLINE_CHARS + 1), 'latex')).toEqual({ status: 'too-large', kind: 'latex' });
  });
});
