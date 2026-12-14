/**
 * What the rendered view's find bar searches (folio-6ov, ADR 0824): the visible text of the preview, block by block, without
 * the parts that are pictures, hidden or the page's own controls. The DOM is only read.
 */
import { afterEach, describe, expect, it } from 'vitest';
import { collectText } from '../../../src/find/previewFind';
import { TextIndex, findMatches } from '../../../src/find/textSearch';

afterEach(() => {
  document.body.replaceChildren();
});

function root(html: string): HTMLElement {
  const el = document.createElement('div');
  el.innerHTML = html;
  document.body.append(el);
  return el;
}

function found(el: HTMLElement, query: string): string[] {
  const index = new TextIndex(collectText(el).pieces);
  return findMatches(index.text, query, { matchCase: false, wholeWord: false }).matches.map((m) => index.text.slice(m.start, m.end));
}

describe('collectText', () => {
  it('joins inline elements of a block, so a match crosses formatting', () => {
    const el = root('<p>Hello <strong>bo</strong><em>ld</em> <a href="#x">wor</a>ld</p><p>next</p>');
    expect(found(el, 'bold world')).toEqual(['bold world']);
    expect(found(el, 'world next')).toEqual([]);
  });

  it('searches table cells, code blocks and footnotes but never across cells', () => {
    const el = root(
      '<table><tr><td>alpha</td><td>beta</td></tr></table>' +
        '<pre><code><span class="k">const</span> <span>value</span> = 1;</code></pre>' +
        '<section class="footnotes"><ol><li id="fn-1"><p>The note <a href="#fnref-1">↩</a></p></li></ol></section>',
    );
    expect(found(el, 'alpha')).toEqual(['alpha']);
    expect(found(el, 'alphabeta')).toEqual([]);
    expect(found(el, 'const value')).toEqual(['const value']);
    expect(found(el, 'the note')).toEqual(['The note']);
  });

  it('treats a line break as a block edge', () => {
    const el = root('<p>one<br>two</p>');
    expect(found(el, 'onetwo')).toEqual([]);
    expect(found(el, 'two')).toEqual(['two']);
  });

  it('skips pictures, hidden content, the MathML copy, the code toolbar, row numbers and the find bar', () => {
    const el = root(
      '<p>visible</p>' +
        '<svg><text>visible</text></svg>' +
        '<p hidden>visible</p>' +
        '<span class="katex"><span class="katex-mathml">visible</span><span class="katex-html">visible</span></span>' +
        '<div class="folio-code-tools"><button>visible</button></div>' +
        '<table><tr><td class="folio-csv-rownum">visible</td><td>cell</td></tr></table>' +
        '<div class="folio-find-dock"><input value="visible"><span>visible</span></div>' +
        '<script>visible</script><style>.visible{}</style>',
    );
    expect(found(el, 'visible')).toEqual(['visible', 'visible']); // the paragraph and KaTeX's visible HTML
  });

  it('searches the summary of a closed details element, and its body only when open', () => {
    const el = root('<details><summary>Title</summary><p>inside</p></details>');
    expect(found(el, 'title')).toEqual(['Title']);
    expect(found(el, 'inside')).toEqual([]);
    el.querySelector('details')?.setAttribute('open', '');
    expect(found(el, 'inside')).toEqual(['inside']);
  });

  it('keeps the text nodes in the order of the pieces', () => {
    const el = root('<p>a<b>b</b>c</p>');
    const { pieces, nodes } = collectText(el);
    expect(pieces.map((p) => p.text)).toEqual(['a', 'b', 'c']);
    expect(nodes.map((n) => n.data)).toEqual(['a', 'b', 'c']);
  });
});
