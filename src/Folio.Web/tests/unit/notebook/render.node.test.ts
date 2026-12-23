import { describe, expect, it } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import { MAX_HTML_CHARS, MAX_OUTPUTS } from '../../../src/notebook/render';
import { all, attr, code, md, nb, parts, pngOf, prints, render, shows, tags, text, whole } from './helpers';

const BASE = 'https://doc-0123456789abcdef.folio.invalid/';
const FOLDER: ContentPolicy = { resourceBase: BASE, remoteAllowed: false };

const blocks = (r: Awaited<ReturnType<typeof render>>, kind: string): number => all(r.blocks.map((b) => b.node), (e) => attr(e, 'data-folio-block') === kind).length;

describe('cells', () => {
  it('are one block each, named, with the lines of the file and their id', async () => {
    const source = nb([md('# Title', { id: 'a1' }), code('x', [], { execution_count: 12 }), code('y', [], { execution_count: null }), { cell_type: 'raw', source: 'as *is*' }]);
    const r = await render(source);
    expect(r.blocks).toHaveLength(4);
    expect(r.blocks.map((b) => (b.node?.t === 'e' ? attr(b.node, 'aria-label') : ''))).toEqual(['Text cell', 'Code cell, run 12', 'Code cell, not run', 'Raw cell']);
    expect(attr(r.blocks[0]?.node as never, 'data-folio-cell')).toBe('a1');
    expect(r.blocks[0]?.line).toBe(3);
    expect(r.lineCount).toBe(source.split('\n').length);
    expect(parts(r, 'prompt').map(text)).toEqual(['[12]', '[ ]']);
    expect(text(r.blocks[3]?.node)).toBe('as *is*');
  });

  it('keep their fingerprint when cells are put in front of them, so only the new ones are drawn', async () => {
    const before = await render(nb([md('one'), code('two', [prints('out')])]));
    const after = await render(nb([md('zero'), md('one'), code('two', [prints('out')])]));
    expect(after.blocks.slice(1).map((b) => b.key)).toEqual(before.blocks.map((b) => b.key));
    expect(after.blocks[1]?.line).toBeGreaterThan(before.blocks[0]?.line ?? 0);
  });

  it('an empty notebook and one of another version say so', async () => {
    expect(whole(await render(nb([])))).toBe('This notebook has no cells.');
    expect(whole(await render(nb([md('x')], { nbformat: 5 })))).toMatch(/nbformat 5/);
    expect(whole(await render(nb([md('x')], { nbformat: 2 })))).toMatch(/nbformat 2/);
  });

  it('a text that is no notebook is an answer, not a failure', async () => {
    const r = await render('{"cells": [');
    expect(r.unreadable).toMatch(/not a complete notebook/);
    expect(r.error).toBeUndefined();
  });

  it('a cell that is nested too deeply is left out alone', async () => {
    const r = await render(nb([md('before'), md('> '.repeat(900) + 'x'), code('x', [shows({ 'text/html': '<div>'.repeat(5000) + 'deep' })]), md('after')]));
    expect(r.error).toBeUndefined();
    expect(text(r.blocks[0]?.node)).toContain('before');
    expect(text(r.blocks[1]?.node)).toContain('nested too deeply');
    expect(text(r.blocks[2]?.node)).toContain('nested too deeply');
    expect(text(r.blocks[3]?.node)).toContain('after');
  });
});

describe('Markdown cells', () => {
  it('go through the Markdown pipeline: headings, tables, math, code, diagrams, alerts', async () => {
    const r = await render(nb([md('## Head\n\n| a |\n|---|\n| 1 |\n\n$x^2$\n\n```python\nx = 1\n```\n\n```mermaid\ngraph TD; A-->B\n```\n\n> [!NOTE]\n> Hi')]));
    expect(attr(tags(r, 'h2')[0], 'id')).toBe('user-content-head');
    expect(tags(r, 'table')).toHaveLength(1);
    expect([blocks(r, 'math'), blocks(r, 'code'), blocks(r, 'mermaid')]).toEqual([1, 1, 1]);
    expect(whole(r)).toContain('Note');
  });

  it('carry no positions of their own text, and task boxes that cannot be clicked', async () => {
    const r = await render(nb([md('- [ ] a\n- [x] b')]));
    const inside = all(r.blocks.flatMap((b) => (b.node?.t === 'e' ? b.node.children : [])), () => true);
    expect(inside.flatMap((e) => e.attrs.map(([n]) => n)).filter((n) => n.startsWith('data-'))).toEqual([]);
    expect(tags(r, 'input')).toHaveLength(2);
    expect(tags(r, 'input').every((i) => attr(i, 'disabled') === '')).toBe(true);
  });

  it('have no front matter', async () => {
    expect(whole(await render(nb([md('---\ntitle: shown\n---\n\nx')])))).toContain('title: shown');
  });

  it('follow the rules for pictures of the document', async () => {
    const source = nb([md('![a](pic.png) ![b](../secret.png) ![c](https://example.com/x.png)')]);
    const r = await render(source, FOLDER);
    expect(tags(r, 'img').map((i) => attr(i, 'src'))).toEqual([`${BASE}pic.png`, undefined, undefined]);
    expect(r.remoteBlocked).toBe(1);
    const allowed = await render(source, { ...FOLDER, remoteAllowed: true });
    expect(attr(tags(allowed, 'img')[2], 'src')).toBe('https://example.com/x.png');
    expect(allowed.remoteBlocked).toBe(0);
  });

  it('show their attachments, in Markdown and in HTML, also under an encoded name', async () => {
    const attachments = { 'my pic.png': { 'image/png': pngOf(4, 3) }, 'a.svg': { 'image/svg+xml': '<svg viewBox="0 0 1 1"/>' } };
    const r = await render(nb([md('![a](attachment:my%20pic.png)\n\n![r][ref]\n\n<img src="attachment:my pic.png" width="9">\n\n[ref]: attachment:a.svg', { attachments })]));
    const src = `data:image/png;base64,${pngOf(4, 3)}`;
    expect(tags(r, 'img').map((i) => attr(i, 'src'))).toEqual([src, expect.stringMatching(/^data:image\/svg\+xml;/), src]);
    expect(attr(tags(r, 'img')[2], 'width')).toBe('9');
  });

  it('say which attachment is missing or not a picture', async () => {
    const attachments = { 'a.html': { 'text/html': '<script>1</script>' }, 'b.png': { 'image/png': 'bm90IGEgcG5n' } };
    const r = await render(nb([md('![x](attachment:no.png) ![y](attachment:a.html) ![z](attachment:b.png)', { attachments })]));
    expect(tags(r, 'img')).toEqual([]);
    expect(whole(r)).toContain('Attachment no.png is missing');
    expect(whole(r)).toContain('Attachment a.html is not a picture');
    expect(whole(r)).toContain('Attachment b.png is not shown');
  });

  it('with footnotes do not share ids', async () => {
    const r = await render(nb([md('A[^1].\n\n[^1]: one'), md('B[^1].\n\n[^1]: two')]));
    const ids = all(r.blocks.map((b) => b.node), (e) => attr(e, 'id') !== undefined).map((e) => attr(e, 'id'));
    expect(ids.length).toBeGreaterThan(4);
    expect(new Set(ids).size).toBe(ids.length);
    for (const link of tags(r, 'a')) expect(ids).toContain(attr(link, 'href')?.slice(1));
  });
});

describe('code cells', () => {
  const highlighted = async (source: string): Promise<boolean> => all((await render(source)).blocks.map((b) => b.node), (e) => e.tag === 'span' && (attr(e, 'style') ?? '').includes('--sl')).length > 0;

  it('are coloured in the language of the notebook, or the one the cell names', async () => {
    expect(await highlighted(nb([code('def f(): return "x"')]))).toBe(true);
    expect(await highlighted(nb([code('fn main() {}')], { metadata: { kernelspec: { language: 'rust' } } }))).toBe(true);
    expect(await highlighted(nb([code('%%bash\necho "hi"')], { metadata: {} }))).toBe(true);
    expect(await highlighted(nb([code('fn main() {}')], { metadata: { language_info: { name: 'no-such' } } }))).toBe(false);
  });

  it('are never drawn as a diagram, whatever language the notebook claims', async () => {
    for (const name of ['mermaid', 'math', 'vega', 'vega-lite', 'geojson', 'topojson']) {
      const r = await render(nb([code('graph TD; A-->B')], { metadata: { language_info: { name } } }));
      expect(blocks(r, 'code')).toBe(1);
      expect(text(parts(r, 'in')[0])).toContain('graph TD');
    }
  });
});

describe('outputs', () => {
  const out = async (...outputs: unknown[]): Promise<Awaited<ReturnType<typeof render>>> => render(nb([code('x', outputs)]));

  it('a stream is joined, loses its terminal codes and shows the last state of a progress line', async () => {
    const r = await out(prints('\u001b[31mred\u001b[0m\n'), prints(['10%\r50%\r', '100%\r\ndone\n']));
    expect(parts(r, 'out')).toHaveLength(1);
    expect(text(parts(r, 'out')[0])).toBe('red\n100%\ndone');
  });

  it('stderr and errors are named in words', async () => {
    const r = await out(prints('careful', 'stderr'), { output_type: 'error', ename: 'ValueError', evalue: 'bad', traceback: ['\u001b[0;31mValueError\u001b[0m', 'line 2'] }, { output_type: 'error', ename: 'KeyError', evalue: 'k' });
    expect(text(parts(r, 'stderr')[0])).toBe('stderrcareful');
    expect(parts(r, 'error').map(text)).toEqual(['ErrorValueError\nline 2', 'ErrorKeyError: k']);
  });

  it('pictures get their size before they load, or the one the notebook asks for', async () => {
    const r = await out(
      shows({ 'image/png': [pngOf(40, 30).slice(0, 10) + '\n', pngOf(40, 30).slice(10)], 'text/plain': '<Figure size 40x30>' }),
      shows({ 'image/png': pngOf(40, 30) }, { 'image/png': { width: 20 } }),
    );
    const [a, b] = tags(r, 'img');
    expect([attr(a, 'src'), attr(a, 'alt'), attr(a, 'width'), attr(a, 'height')]).toEqual([`data:image/png;base64,${pngOf(40, 30)}`, '<Figure size 40x30>', '40', '30']);
    expect([attr(b, 'width'), attr(b, 'height'), attr(b, 'alt')]).toEqual(['20', '15', 'Picture made by the cell']);
  });

  it('a picture that is damaged or has too many pixels is not loaded; the page says why and shows the text', async () => {
    const r = await out(shows({ 'image/png': pngOf(60000, 60000), 'text/plain': 'the figure' }), shows({ 'image/jpeg': 'AAAA' }), shows({ 'image/gif': '"><script>' }));
    expect(tags(r, 'img')).toEqual([]);
    expect(whole(r)).toContain('60,000 × 60,000 pixels, and Folio shows at most 25,000,000');
    expect(whole(r)).toContain('the figure');
    expect(parts(r, 'note').filter((n) => text(n).includes('damaged'))).toHaveLength(2);
  });

  it('SVG is shown only as a picture', async () => {
    const r = await out(shows({ 'image/svg+xml': '<svg onload="window.__pwned=1"><script>window.__pwned=1</script></svg>' }));
    const src = attr(tags(r, 'img')[0], 'src') ?? '';
    expect(src).toMatch(/^data:image\/svg\+xml;charset=utf-8,/);
    expect(decodeURIComponent(src)).toContain('xmlns="http://www.w3.org/2000/svg"');
    expect(tags(r, 'svg')).toEqual([]);
    expect(tags(r, 'script')).toEqual([]);
  });

  it('HTML goes through the sanitizer, and what a reader would miss is named', async () => {
    const r = await out(shows({ 'text/html': '<style>td{color:red}</style><table class="dataframe"><tr><td onclick="x()">1</td></tr></table>', 'text/plain': 'plain' }));
    expect(tags(r, 'table')).toHaveLength(1);
    expect(tags(r, 'td')[0]?.attrs).toEqual([]);
    expect(tags(r, 'style')).toEqual([]);
    expect(whole(r)).toMatch(/Left out: scripts and other active parts/);
    expect(whole(r)).not.toContain('plain');
    expect(whole(await out(shows({ 'text/html': '<style>x{}</style><b>ok</b>' })))).not.toContain('Left out');
  });

  it('remote pictures in HTML follow the rules of the document', async () => {
    const r = await out(shows({ 'text/html': '<img src="https://example.com/t.png">' }));
    expect(attr(tags(r, 'img')[0], 'src')).toBeUndefined();
    expect(r.remoteBlocked).toBe(1);
  });

  it('HTML that is only a script gives way to the next form', async () => {
    const r = await out(shows({ 'text/html': '<div><div id="p"></div><script>draw()</script></div>', 'text/plain': 'Figure()' }));
    expect(text(parts(r, 'out')[0])).toBe('Figure()Left out: scripts. Folio does not run code from a notebook.');
  });

  it('JavaScript, widgets and charts that need code are named, never shown', async () => {
    const r = await out(
      shows({ 'application/javascript': 'alert(1)', 'text/plain': '<Javascript object>' }),
      shows({ 'application/vnd.jupyter.widget-view+json': { model_id: 'x' }, 'text/plain': 'IntSlider(value=0)' }),
      shows({ 'application/vnd.plotly.v1+json': { data: [] } }),
      shows({ 'application/x-thing': 'zz' }),
      shows({}),
    );
    expect(whole(r)).not.toContain('alert(1)');
    expect(parts(r, 'note').map(text)).toEqual([
      'Left out: JavaScript. Folio does not run code from a notebook.',
      'Left out: an interactive widget. Folio does not run code from a notebook.',
      'Left out: an interactive chart. Folio does not run code from a notebook.',
      'This output has no form Folio can show (application/x-thing).',
      'This output is empty.',
    ]);
  });

  it('Markdown and LaTeX are drawn; text around formulas stays text', async () => {
    const r = await out(shows({ 'text/markdown': '**bold**' }), shows({ 'text/latex': '$\\displaystyle x^2$' }), shows({ 'text/latex': '\\begin{align}a&=b\\end{align}' }), shows({ 'text/latex': 'Let $a$ and $b$ be' }));
    expect(tags(r, 'strong')).toHaveLength(1);
    expect(blocks(r, 'math')).toBe(4);
    expect(r.blockErrors).toBe(0);
    expect(whole(r)).toContain('Let ');
  });

  it('JSON keeps the characters of the file', async () => {
    const source = nb([code('x', [shows({ 'application/json': { n: 'N', a: 1 } })])]).replace('"N"', '12345678901234567890.10');
    expect(whole(await render(source))).toContain('"n": 12345678901234567890.10');
  });

  it('a long text shows its start, more on demand, and a word about the rest', async () => {
    const lines = (n: number): string => Array.from({ length: n }, (_, i) => `line ${String(i + 1)}`).join('\n');
    const short = await out(prints(lines(200)));
    expect(tags(short, 'details')).toEqual([]);
    const more = await out(prints(lines(1300)), prints(lines(201), 'stderr'));
    expect(tags(more, 'summary').map(text)).toEqual(['Show 1,100 more lines', 'Show 1 more line']);
    expect(tags(more, 'details').map((d) => attr(d, 'data-folio-more'))).toEqual(['0', '1']);
    expect(text(tags(more, 'details')[0])).toMatch(/linesline 201\n[\s\S]*line 1300$/);
    expect(parts(more, 'note')).toEqual([]);
    const long = await out(prints(lines(5000)));
    expect(text(parts(long, 'out')[0])).toMatch(/line 2200This output is longer\. Switch to Raw/);
    const one = await out(prints('x'.repeat(500_000)));
    expect(text(tags(one, 'pre')[1])).toHaveLength(20_000);
    expect(text(tags(one, 'summary')[0])).toBe('Show more');
    expect(text(tags(one, 'details')[0])).toHaveLength(200_000 + 'Show more'.length);
  });

  it('too much HTML and too many outputs are cut off, and said', async () => {
    const r = await render(nb([code('x', [shows({ 'text/html': `<b>${'y'.repeat(MAX_HTML_CHARS)}</b>`, 'text/plain': 'short' })]), code('z', Array.from({ length: MAX_OUTPUTS + 5 }, () => shows({ 'text/plain': 'o' })))]));
    expect(text(r.blocks[0]?.node)).toMatch(/shortThe HTML of this output is not shown/);
    expect(text(r.blocks[1]?.node)).toMatch(/5 more outputs of this cell are not shown/);
  });
});
