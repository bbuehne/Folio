// @vitest-environment jsdom
// Copy as rich text on the page (folio-u6y.3, ADR 0620 to 0622): what a selection of the rendered preview becomes on the
// clipboard (HTML fragment, RTF, plain text, image list), that the export's cleaning runs on it, that the XSS corpus
// rendered through the real pipeline leaves nothing executable in any form, and the copy and context-menu gestures.
// jsdom, not happy-dom: DOMPurify refuses to sanitize in place under happy-dom 21 (patchBlocks).
import { readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { BridgeRequestError } from '../../../src/bridge/client';
import type { ClipboardRichSelectionResult, ContentPolicy } from '../../../src/bridge/protocol';
import { extractSelection } from '../../../src/clipboard/extract';
import { escapeRtf, toRtf } from '../../../src/clipboard/rtf';
import { toPlainText } from '../../../src/clipboard/plainText';
import { cleanSelection } from '../../../src/clipboard/clean';
import { COPY_RICH_TEXT_COMMAND, EMPTY_SELECTION, RichCopy, richSelection } from '../../../src/clipboard/richCopy';
import { IMAGE_TOKEN } from '../../../src/export/assemble';
import { patchBlocks } from '../../../src/render/patch';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { XSS_CORPUS } from '../render/xssCorpus';

const BASE = 'https://doc-0123456789abcdef.folio.invalid/';
const LOCAL: ContentPolicy = { resourceBase: BASE, remoteAllowed: false };
const REMOTE_OK: ContentPolicy = { resourceBase: BASE, remoteAllowed: true };
const NONCE = '0123456789abcdef0123456789abcdef';

let renderer: MarkdownRenderer;
beforeAll(() => {
  renderer = new MarkdownRenderer();
});

afterEach(() => {
  document.body.replaceChildren();
  window.getSelection()?.removeAllRanges();
});

/** A preview pane with its article, attached to the document (selections need live nodes). */
function pane(html: string): { root: HTMLElement; article: HTMLElement } {
  const root = document.createElement('div');
  root.id = 'folio-preview';
  const article = document.createElement('article');
  article.className = 'folio-markdown';
  article.innerHTML = html;
  root.append(article);
  document.body.append(root);
  return { root, article };
}

/** Renders Markdown through the worker renderer and the page's DOM patch (DOMPurify), like the live preview. */
async function rendered(markdown: string, policy: ContentPolicy = LOCAL): Promise<{ root: HTMLElement; article: HTMLElement }> {
  const response = await renderer.renderAsync({ id: 1, text: markdown, baseId: null, policy });
  const p = pane('');
  patchBlocks(p.article, [], response.blocks, policy);
  return p;
}

function selectAll(node: Node): Selection {
  const selection = window.getSelection();
  if (selection === null) throw new Error('no selection');
  const range = document.createRange();
  range.selectNodeContents(node);
  selection.removeAllRanges();
  selection.addRange(range);
  return selection;
}

function select(start: Node, startOffset: number, end: Node, endOffset: number): Selection {
  const selection = window.getSelection();
  if (selection === null) throw new Error('no selection');
  const range = document.createRange();
  range.setStart(start, startOffset);
  range.setEnd(end, endOffset);
  selection.removeAllRanges();
  selection.addRange(range);
  return selection;
}

function textNode(root: Element, text: string): Text {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let n = walker.nextNode(); n !== null; n = walker.nextNode()) if (n.nodeValue?.includes(text) === true) return n as Text;
  throw new Error(`no text node with '${text}'`);
}

function fragment(result: ClipboardRichSelectionResult): HTMLElement {
  const holder = document.implementation.createHTMLDocument('').createElement('div');
  holder.innerHTML = result.html;
  const div = holder.firstElementChild;
  if (!(div instanceof HTMLElement) || holder.children.length !== 1 || div.localName !== 'div') throw new Error('The fragment is not one div.');
  return div;
}

describe('extractSelection', () => {
  it('returns null for no selection, a collapsed one, and one outside the article', () => {
    const { article } = pane('<p>inside</p>');
    const outside = document.createElement('p');
    outside.textContent = 'outside';
    document.body.append(outside);
    expect(extractSelection(null, article)).toBeNull();
    const text = textNode(article, 'inside');
    expect(extractSelection(select(text, 2, text, 2), article)).toBeNull();
    expect(extractSelection(selectAll(outside), article)).toBeNull();
  });

  it('wraps a selection inside a list item in the item and its list, and one inside a cell in its row and table', () => {
    const { article } = pane('<ul><li>alpha</li><li>beta gamma</li></ul><table><tbody><tr><td>c1</td><td>cell two</td></tr></tbody></table>');
    const beta = textNode(article, 'beta');
    let extracted = extractSelection(select(beta, 0, beta, 4), article);
    expect(extracted?.root.innerHTML).toBe('<ul><li>beta</li></ul>');
    const cell = textNode(article, 'cell two');
    extracted = extractSelection(select(cell, 5, cell, 8), article);
    expect(extracted?.root.innerHTML).toBe('<table><tbody><tr><td>two</td></tr></tbody></table>');
  });

  it('clamps a selection that starts before the article to it, and copies into an inert document', () => {
    const { root, article } = pane('<h2>Title</h2><p>Body text</p>');
    const before = document.createElement('div');
    before.className = 'folio-remote-bar';
    before.textContent = 'Remote content is blocked';
    root.insertBefore(before, article);
    const body = textNode(article, 'Body');
    const extracted = extractSelection(select(before.firstChild as Text, 0, body, 4), article);
    expect(extracted?.root.innerHTML).toBe('<h2>Title</h2><p>Body</p>');
    expect(extracted?.root.ownerDocument).not.toBe(document);
    expect(extracted?.root.ownerDocument.defaultView).toBeNull();
  });

  it('pairs the live blocks it touched, even a block the range starts inside', () => {
    const { article } = pane(
      '<p>Sum <span class="folio-math folio-math-inline" data-folio-block="math" data-folio-display="inline" role="img" aria-label="a+b"><span class="katex">a+b</span></span> done</p>' +
        '<div class="folio-mermaid" data-folio-block="mermaid" data-folio-block-state="done"><pre class="folio-mermaid-source"><code>flowchart LR\n  A --&gt; B\n</code></pre><svg xmlns="http://www.w3.org/2000/svg"><text>A</text></svg></div>',
    );
    const katex = textNode(article, 'a+b');
    const svgText = textNode(article, 'A');
    const extracted = extractSelection(select(katex, 1, svgText, 1), article);
    expect(extracted?.blocks).toEqual([
      { kind: 'math', source: 'a+b', display: false },
      { kind: 'mermaid', source: 'flowchart LR\n  A --> B\n', display: true },
    ]);
  });
});

describe('richSelection', () => {
  it('is empty without a selection in the preview', () => {
    const { article } = pane('<p>x</p>');
    expect(richSelection(window.getSelection(), article, LOCAL, NONCE)).toEqual(EMPTY_SELECTION);
  });

  it('keeps headings, lists, tables, links, code and images, and drops app UI, classes and page attributes', () => {
    const { article } = pane(
      '<h1 id="user-content-title" data-source-start="1">Ünïcödé 😀 title</h1>' +
        '<p>Read <a href="https://example.com/a?b=1&amp;c=2" title="t">the docs</a>, <a href="other.md">a file</a> and <a href="#user-content-title">top</a>; <strong>bold</strong> <em>it</em> <code>x = 1</code>.</p>' +
        '<ol start="3"><li>three<ul><li>nested</li></ul></li><li>four</li></ol>' +
        '<table><thead><tr><th align="right">H</th><th>I</th></tr></thead><tbody><tr><td>1</td><td>2</td></tr></tbody></table>' +
        '<pre class="folio-code" data-folio-block="code" data-folio-lang="ts" data-folio-block-state="done"><div class="folio-code-tools"><button>Copy</button></div><code class="language-ts"><span class="line"><span style="--sl:#cf222e;--sd:#ff7b72" class="fb">const</span> a = 1;</span>\n</code></pre>' +
        `<p><img src="${BASE}images/a%20b.png" alt="Chart" loading="lazy"> <img alt="blocked one" title="Remote image not loaded: https://x.test/a.png"></p>`,
    );
    const result = richSelection(selectAll(article), article, LOCAL, NONCE);
    expect(result.empty).toBe(false);
    const div = fragment(result);
    expect(div.querySelector('h1')?.textContent).toBe('Ünïcödé 😀 title');
    expect(div.querySelector('h1')?.attributes).toHaveLength(0);
    const links = [...div.querySelectorAll('a')];
    expect(links.map((a) => a.getAttribute('href'))).toEqual(['https://example.com/a?b=1&c=2']);
    expect(div.textContent).toContain('a file');
    expect(div.textContent).toContain('top');
    expect(div.querySelector('ol')?.getAttribute('start')).toBe('3');
    expect(div.querySelector('ol > li > ul > li')?.textContent).toBe('nested');
    expect(div.querySelector('th')?.getAttribute('style')).toContain('text-align:right');
    expect(div.querySelector('td')?.getAttribute('style')).toContain('border:1px solid');
    expect(div.querySelector('pre')?.getAttribute('style')).toContain('Consolas');
    expect(div.querySelector('pre span[style]')?.getAttribute('style')).toBe('color:#cf222e;font-weight:bold');
    expect(div.querySelector('button, .folio-code-tools')).toBeNull();
    expect(result.html).not.toMatch(/class=|data-|id=|loading=/);
    const img = div.querySelector('img');
    expect(img?.getAttribute('src')).toMatch(IMAGE_TOKEN);
    expect(result.images).toEqual([{ token: img?.getAttribute('src'), url: `${BASE}images/a%20b.png`, alt: 'Chart' }]);
    expect(div.querySelectorAll('img')).toHaveLength(1);
    expect(div.textContent).toContain('[blocked one]');
  });

  it('writes formulas as TeX and diagrams, charts and maps as their source (ADR 0621)', () => {
    const { article } = pane(
      '<p>Inline <span class="folio-math folio-math-inline" data-folio-block="math" data-folio-display="inline" role="img" aria-label="e^{i\\pi}+1=0"><span class="katex"><span class="katex-html">e i π</span></span></span>.</p>' +
        '<div class="folio-math folio-math-display" data-folio-block="math" data-folio-display="block" role="img" aria-label="\\int_0^1 x\\,dx"><span class="katex-display">∫</span></div>' +
        '<span class="folio-math folio-math-inline folio-block-error" data-folio-block="math" data-folio-error="true" role="note"><span class="folio-block-error-title">Math error</span> bad <code class="folio-block-error-source">\\frac{</code></span>' +
        '<div class="folio-mermaid" data-folio-block="mermaid" data-folio-block-state="done"><pre class="folio-mermaid-source"><code>flowchart LR\n  A --&gt; B\n</code></pre><svg xmlns="http://www.w3.org/2000/svg"><text>A</text></svg></div>' +
        '<div class="folio-vega" data-folio-block="vega" data-folio-lang="vega-lite" data-folio-block-state="done"><pre class="folio-vega-source"><code>{"mark":"bar"}</code></pre><svg xmlns="http://www.w3.org/2000/svg"></svg></div>',
    );
    const result = richSelection(selectAll(article), article, LOCAL, NONCE);
    const div = fragment(result);
    expect(div.querySelector('svg, .katex')).toBeNull();
    const codes = [...div.querySelectorAll('code')].map((c) => c.textContent);
    expect(codes).toEqual(['$e^{i\\pi}+1=0$', '$$\n\\int_0^1 x\\,dx\n$$', '$\\frac{$', 'flowchart LR\n  A --> B', '{"mark":"bar"}']);
    expect(result.text).toContain('Inline $e^{i\\pi}+1=0$.');
    expect(result.text).toContain('flowchart LR\n  A --> B\n');
    expect(result.rtf).toContain('flowchart LR\\line   A --> B');
  });

  it('copies part of a formula as the whole formula', () => {
    const { article } = pane('<p>x <span class="folio-math folio-math-inline" data-folio-block="math" data-folio-display="inline" role="img" aria-label="\\sqrt{2}"><span class="katex">√2 long</span></span> y</p>');
    const inner = textNode(article, '√2');
    const result = richSelection(select(inner, 0, inner, 2), article, LOCAL, NONCE);
    expect(fragment(result).innerHTML).toBe('<p><code style="font-family:Consolas,\'Courier New\',monospace">$\\sqrt{2}$</code></p>');
  });

  it('turns task checkboxes into ballot boxes and removes comments', () => {
    const { article } = pane('<ul class="contains-task-list"><li class="task-list-item"><input type="checkbox" checked disabled data-task-marker="3"> done</li><li><input type="checkbox" disabled> open</li></ul><!--StartFragment--><p>x<!--EndFragment--></p>');
    const result = richSelection(selectAll(article), article, LOCAL, NONCE);
    expect(result.html).not.toContain('<!--');
    expect(result.html).not.toContain('<input');
    expect(result.text).toBe('- \u2611 done\n- \u2610 open\n\nx\n');
  });

  it('puts the drawn size of each image on it and in its list entry', () => {
    const { article } = pane(`<p><img src="${BASE}a.png" alt="a"></p>`);
    const img = article.querySelector('img');
    if (img === null) throw new Error('no img');
    Object.defineProperty(img, 'width', { value: 320.4 });
    Object.defineProperty(img, 'height', { value: 200 });
    const result = richSelection(selectAll(article), article, LOCAL, NONCE);
    expect(result.images).toEqual([{ token: `folio-export-image-${NONCE}-0`, url: `${BASE}a.png`, alt: 'a', width: 320, height: 200 }]);
    expect(fragment(result).querySelector('img')?.getAttribute('width')).toBe('320');
    expect(result.rtf).toContain(`{\\*\\folioimage folio-export-image-${NONCE}-0}`);
  });

  it('keeps an inline data: image in the HTML and lists no token for it', () => {
    const { article } = pane('<p><img src="data:image/png;base64,iVBORw0KGgo=" alt="dot"></p>');
    const result = richSelection(selectAll(article), article, LOCAL, NONCE);
    expect(result.images).toEqual([]);
    expect(fragment(result).querySelector('img')?.getAttribute('src')).toBe('data:image/png;base64,iVBORw0KGgo=');
    expect(result.rtf).toContain('[dot]');
  });

  it('works on what the real pipeline renders, with remote images only when allowed', async () => {
    const markdown = '# Heading\n\n| a | b |\n|---|--:|\n| 1 | 2 |\n\n- one\n- two\n\n![l](images/x.png) ![r](https://images.example.test/r.png)\n';
    for (const policy of [LOCAL, REMOTE_OK]) {
      const { article } = await rendered(markdown, policy);
      const result = richSelection(selectAll(article), article, policy, NONCE);
      const div = fragment(result);
      expect(div.querySelector('h1')?.textContent).toBe('Heading');
      expect(div.querySelectorAll('td')).toHaveLength(2);
      expect(div.querySelectorAll('ul > li')).toHaveLength(2);
      expect(result.images.map((i) => i.url)).toEqual(policy.remoteAllowed ? [`${BASE}images/x.png`, 'https://images.example.test/r.png'] : [`${BASE}images/x.png`]);
      expect(result.text).toBe(`Heading\n\na\tb\n1\t2\n\n- one\n- two\n\n[l] ${policy.remoteAllowed ? '[r]' : '[r]'}\n`);
      window.getSelection()?.removeAllRanges();
      document.body.replaceChildren();
    }
  });

  // The sample the WPF paste test (Folio.App.Wpf.Tests.RichClipboardPasteTests) and Core read: what this writer produces
  // for a document with every kind of block, kept in tests/bridge-contract/clipboard so the window test pastes real output.
  // FOLIO_UPDATE_GOLDEN=1 rewrites it after a deliberate change to the writer.
  it('produces the committed paste sample for the window test', async () => {
    const markdown = [
      '# Rich copy ü',
      '',
      'Some **bold**, *italic* and `code` with a [link](https://example.com/a?b=1&c=2).',
      '',
      '- one',
      '  - nested',
      '- two',
      '',
      '1. first',
      '2. second',
      '',
      '| Name | Value |',
      '|------|------:|',
      '| a    | 1     |',
      '',
      '```js',
      'const x = 1;',
      '```',
      '',
      '> quoted',
      '',
      '![chart](images/chart.png)',
      '',
    ].join('\n');
    const { article } = await rendered(markdown, LOCAL);
    const result = richSelection(selectAll(article), article, LOCAL, NONCE);
    const goldenPath = resolve(import.meta.dirname, '../../../../../tests/bridge-contract/clipboard/rich-selection.json');
    if (process.env.FOLIO_UPDATE_GOLDEN === '1') writeFileSync(goldenPath, `${JSON.stringify(result, null, 2)}\n`, 'utf8');
    // Parsed, so a checkout that turns the file's line ends into CRLF still compares equal.
    expect(result).toEqual(JSON.parse(readFileSync(goldenPath, 'utf8')));
    expect(result.images).toEqual([{ token: `folio-export-image-${NONCE}-0`, url: `${BASE}images/chart.png`, alt: 'chart' }]);
  });

  it('leaves nothing executable or loadable in any form for the XSS corpus', async () => {
    for (const policy of [LOCAL, REMOTE_OK]) {
      for (const c of XSS_CORPUS) {
        const { article } = await rendered(c.markdown, policy);
        const result = richSelection(selectAll(article), article, policy, NONCE);
        if (result.empty) continue;
        const div = fragment(result);
        expect(div.querySelector('script, iframe, frame, object, embed, base, meta, link, form, template, style, svg, math, input, button, textarea, select'), c.name).toBeNull();
        for (const el of [div, ...div.querySelectorAll('*')]) {
          for (const attr of el.attributes) {
            expect(attr.name.startsWith('on'), `${c.name}: ${attr.name}`).toBe(false);
            expect(['href', 'title', 'src', 'alt', 'width', 'height', 'start', 'type', 'value', 'colspan', 'rowspan', 'scope', 'span', 'style'], `${c.name}: ${attr.name}`).toContain(attr.name);
          }

          if (el.localName === 'a') expect(el.getAttribute('href'), c.name).toMatch(/^(https?|mailto):/i);
          if (el.localName === 'img') expect(el.getAttribute('src'), c.name).toMatch(/^(folio-export-image-[0-9a-f]{32}-\d+$|data:image\/)/);
          const style = el.getAttribute('style') ?? '';
          expect(style, c.name).not.toMatch(/url\(|expression|@import|javascript:/i);
        }

        for (const image of result.images) {
          expect(image.url.startsWith(BASE) || (policy.remoteAllowed && image.url.startsWith('https://')), c.name).toBe(true);
        }

        // `javascript:` may appear as text (the TeX source of `\href{javascript:...}` is shown as code, ADR 0621); every
        // attribute that could carry it was checked above.
        expect(result.html, c.name).not.toMatch(/<script/i);
        // RTF: only the writer's own control words (document text is escaped, so `\object` or `\field` cannot come from
        // it), and no field but a hyperlink.
        for (const word of controlWords(result.rtf)) expect(RTF_WORDS, `${c.name}: \\${word}`).toContain(word);
        for (const field of result.rtf.matchAll(/\\fldinst\{([^}]*)\}/g)) expect(field[1], c.name).toMatch(/^HYPERLINK "(https?|mailto):/);
        expect(balancedGroups(result.rtf), c.name).toBe(true);
      }
    }
  }, 60_000);
});

/** Every control word `rtf.ts` may write. */
const RTF_WORDS = [
  'rtf', 'ansi', 'ansicpg', 'deff', 'uc', 'fonttbl', 'f', 'fswiss', 'fmodern', 'fcharset', 'colortbl', 'red', 'green', 'blue',
  'listtable', 'list', 'listtemplateid', 'listhybrid', 'listlevel', 'levelnfc', 'levelnfcn', 'leveljc', 'leveljcn', 'levelfollow',
  'levelstartat', 'leveltext', 'levelnumbers', 'fi', 'li', 'lin', 'listname', 'listid', 'listoverridetable', 'listoverride',
  'listoverridecount', 'ls', 'ilvl', 'listtext', 'tab', 'fs', 'pard', 'plain', 'sa', 'sb', 'par', 'b', 'i', 'ul', 'strike',
  'super', 'sub', 'highlight', 'line', 'u', 'field', 'fldinst', 'fldrslt', 'cf', 'brdrb', 'brdrs', 'brdrw', 'brsp',
  'trowd', 'trgaph', 'trleft', 'clbrdrt', 'clbrdrl', 'clbrdrb', 'clbrdrr', 'brdrcf', 'cellx', 'intbl', 'ql', 'qr', 'qc', 'cell',
  'row', 'folioimage',
];

/** The control words of `rtf` (escaped `\\`, `\{`, `\}`, `\'xx` and `\*` are not words). */
function controlWords(rtf: string): string[] {
  return [...rtf.matchAll(/\\(\\|\{|\}|\*|'[0-9a-f]{2}|[a-z]+)/gi)].map((m) => m[1] ?? '').filter((w) => /^[a-z]+$/i.test(w));
}

/** True when the RTF's unescaped braces balance and the document is one group. */
function balancedGroups(rtf: string): boolean {
  let depth = 0;
  for (let i = 0; i < rtf.length; i++) {
    const ch = rtf[i];
    if (ch === '\\') {
      i++;
      continue;
    }

    if (ch === '{') depth++;
    if (ch === '}') {
      depth--;
      if (depth === 0 && i !== rtf.length - 1) return false;
    }

    if (depth < 0) return false;
  }

  return depth === 0;
}

describe('escapeRtf', () => {
  it('escapes control characters of RTF and writes everything outside ASCII as \\u', () => {
    expect(escapeRtf('a\\b{c}d')).toBe('a\\\\b\\{c\\}d');
    expect(escapeRtf('é😀\u0001\t\n')).toBe('\\u233?\\u-10179?\\u-8704?\\tab \\line ');
    expect(escapeRtf('\\par }{\\object')).toBe('\\\\par \\}\\{\\\\object');
  });
});

describe('toRtf', () => {
  function rtfOf(html: string): string {
    const div = document.createElement('div');
    div.innerHTML = html;
    return toRtf(div);
  }

  it('writes one balanced document with fonts, headings, emphasis, links and code', () => {
    const rtf = rtfOf('<h2>Head</h2><p>a <strong>b</strong> <em>c</em> <code>d</code> <a href="https://x.test/?q=&quot;1&quot;">e</a> <del>f</del></p><pre><code>  x\n  y\n</code></pre>');
    expect(rtf.startsWith('{\\rtf1\\ansi')).toBe(true);
    expect(balancedGroups(rtf)).toBe(true);
    expect(rtf).toContain('\\b\\fs32\\sb240 Head\\par}');
    expect(rtf).toContain('{\\b b}');
    expect(rtf).toContain('{\\i c}');
    expect(rtf).toContain('{\\f1 d}');
    expect(rtf).toContain('{\\strike f}');
    expect(rtf).toContain('{\\field{\\*\\fldinst{HYPERLINK "https://x.test/?q=%221%22"}}{\\fldrslt{\\ul\\cf1 e}}}');
    expect(rtf).toContain('\\f1\\fs20   x\\line   y\\par}');
  });

  it('writes lists through the list table, numbered from start, nested one level down', () => {
    const rtf = rtfOf('<ol start="4"><li>four<ul><li>dot</li></ul></li><li>five</li></ol>');
    expect(rtf).toContain('{\\*\\listtable{\\list\\listtemplateid1');
    expect(rtf).toContain('\\levelstartat4');
    expect(rtf).toContain('\\ls1\\ilvl0\\fi-360\\li720{\\listtext 4.\\tab}');
    expect(rtf).toContain('\\ls1\\ilvl1\\fi-360\\li1080{\\listtext \\u8226 ?\\tab}');
    expect(rtf).toContain('{\\listtext 5.\\tab}');
  });

  it('writes tables as rows of cells with borders, header cells bold', () => {
    const rtf = rtfOf('<table><tr><th>A</th><th style="text-align:right">B</th></tr><tr><td>1</td></tr></table>');
    expect((rtf.match(/\\row/g) ?? []).length).toBe(2);
    expect(rtf).toContain('\\intbl\\ql\\fs22\\b A\\cell');
    expect(rtf).toContain('\\intbl\\qr\\fs22\\b B\\cell');
    // A short row is filled with empty cells.
    expect(rtf).toMatch(/\\intbl\\ql\\fs22 1\\cell\n\\pard\\plain\\intbl\\ql\\fs22 \\cell/);
  });
});

describe('plain text', () => {
  it('writes code exactly, quotes with a marker, rules and line breaks', () => {
    const div = document.createElement('div');
    div.innerHTML = '<blockquote><p>quoted</p></blockquote><hr><p>a<br>b</p><pre><code>  indented\n\tTab\n</code></pre>';
    expect(toPlainText(div)).toBe('> quoted\n\n---\n\na\nb\n\n  indented\n\tTab\n');
  });
});

describe('cleanSelection', () => {
  it('runs the export cleaning: no handler, no script, no srcset', () => {
    const { article } = pane(`<p onclick="x()">t <img src="${BASE}a.png" srcset="${BASE}b.png 2x" onerror="x()"></p><script>x()</script>`);
    const extracted = extractSelection(selectAll(article), article);
    if (extracted === null) throw new Error('nothing extracted');
    const { root } = cleanSelection(extracted, LOCAL, NONCE);
    expect(root.innerHTML).not.toMatch(/onclick|onerror|srcset|script/);
  });
});

describe('RichCopy', () => {
  function setup(invoke = vi.fn()): { copy: RichCopy; root: HTMLElement; article: HTMLElement; invoke: typeof invoke } {
    const { root, article } = pane('<h2>Title</h2><p>Body <strong>text</strong></p>');
    const copy = new RichCopy({ window, previewRoot: root, currentDocId: () => 'd1', policy: () => LOCAL, invokeHostCopy: invoke, nonce: () => NONCE });
    return { copy, root, article, invoke };
  }

  function copyEvent(): { event: Event; data: Map<string, string> } {
    const data = new Map<string, string>();
    const event = new Event('copy', { bubbles: true, cancelable: true });
    Object.defineProperty(event, 'clipboardData', { value: { setData: (type: string, value: string) => data.set(type, value) } });
    return { event, data };
  }

  it('answers clipboard.richSelection for the open document and refuses another', () => {
    const { copy, article } = setup();
    selectAll(article);
    const result = copy.selection('d1');
    expect(result.empty).toBe(false);
    expect(result.text).toBe('Title\n\nBody text\n');
    expect(() => copy.selection('other')).toThrow(BridgeRequestError);
    copy.dispose();
  });

  it('turns a copy in the preview into the plain text now and the host command', () => {
    const { copy, article, invoke } = setup();
    selectAll(article);
    const { event, data } = copyEvent();
    article.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true);
    expect(data.get('text/plain')).toBe('Title\n\nBody text\n');
    expect(invoke).toHaveBeenCalledTimes(1);
    expect(COPY_RICH_TEXT_COMMAND).toBe('markdown.copyRichText');
    copy.dispose();
  });

  it('leaves a copy elsewhere alone', () => {
    const { copy, invoke } = setup();
    const editor = document.createElement('textarea');
    editor.value = 'code';
    document.body.append(editor);
    selectAll(editor);
    const { event, data } = copyEvent();
    editor.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(false);
    expect(data.size).toBe(0);
    expect(invoke).not.toHaveBeenCalled();
    copy.dispose();
  });

  it('opens a context menu in the article whose Copy runs the host command and keeps the selection', () => {
    const { copy, article, invoke } = setup();
    selectAll(article);
    article.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 10, clientY: 20 }));
    const menu = document.querySelector('.folio-context-menu[role=menu]');
    expect(menu).not.toBeNull();
    const items = [...(menu?.querySelectorAll('[role=menuitem]') ?? [])] as HTMLButtonElement[];
    expect(items.map((i) => i.textContent)).toEqual(['CopyCtrl+C', 'Select AllCtrl+A']);
    expect(document.activeElement).toBe(items[0]);
    const down = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
    items[0]?.dispatchEvent(down);
    expect(down.defaultPrevented).toBe(true);
    items[0]?.click();
    expect(invoke).toHaveBeenCalledTimes(1);
    expect(document.querySelector('.folio-context-menu')).toBeNull();
    copy.dispose();
  });

  it('offers Add Comment for a selection when the host takes comments, with the selection back in place', () => {
    const { root, article } = pane('<p>Body text</p>');
    const seen: string[] = [];
    const copy = new RichCopy({
      window,
      previewRoot: root,
      currentDocId: () => 'd1',
      policy: () => LOCAL,
      invokeHostCopy: vi.fn(),
      addComment: () => seen.push(window.getSelection()?.toString() ?? ''),
    });
    const open = (): HTMLButtonElement | undefined => {
      article.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true }));
      return ([...document.querySelectorAll('.folio-context-menu [role=menuitem]')] as HTMLButtonElement[]).find((i) => i.textContent === 'Add Comment');
    };
    window.getSelection()?.removeAllRanges();
    expect(open()?.disabled).toBe(true);
    selectAll(article);
    open()?.click();
    expect(seen).toEqual(['Body text']);
    copy.dispose();
  });

  it('disables Copy without a selection, selects the article with Select All, and closes on Escape', () => {
    const { copy, article } = setup();
    article.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true }));
    const items = [...document.querySelectorAll('.folio-context-menu [role=menuitem]')] as HTMLButtonElement[];
    expect(items[0]?.disabled).toBe(true);
    items[1]?.click();
    expect(window.getSelection()?.toString()).toContain('Body text');
    article.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true }));
    const menu = document.querySelector('.folio-context-menu');
    menu?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(document.querySelector('.folio-context-menu')).toBeNull();
    copy.dispose();
  });
});
