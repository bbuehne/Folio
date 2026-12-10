// The worker side of Mermaid diagrams (folio-7aq.7, ADR 0290): a ```mermaid fence becomes the mermaid scope
// root holding its source as text; nothing is rendered in the worker. Node environment: the stage is DOM-free.
import { describe, expect, it } from 'vitest';
import { BLOCK_ATTRIBUTE } from '../../../src/render/blockPolicy';
import type { LightNode } from '../../../src/render/blocks';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { violations } from './xssChecks';

type El = Extract<LightNode, { t: 'e' }>;

function elements(node: LightNode | undefined, out: El[] = []): El[] {
  if (node?.t !== 'e') return out;
  out.push(node);
  for (const c of node.children) elements(c, out);
  return out;
}

const text = (node: LightNode | undefined): string => (node === undefined ? '' : node.t === 'x' ? node.text : node.children.map(text).join(''));
const attr = (el: El, name: string): string | undefined => el.attrs.find(([n]) => n === name)?.[1];
const POLICY = { resourceBase: null, remoteAllowed: false };

describe('mermaid fences in the worker', () => {
  it('become mermaid scope roots with the source as text and source positions', async () => {
    const renderer = new MarkdownRenderer();
    const r = await renderer.renderAsync({ id: 1, text: 'Intro\n\n```mermaid\nflowchart TD\n  A["<img src=x onerror=alert(1)>"] --> B\n```\n\n```Mermaid\nx\n```\n', baseId: null });
    const all = r.blocks.flatMap((b) => elements(b.node));
    const roots = all.filter((el) => attr(el, BLOCK_ATTRIBUTE) === 'mermaid');
    expect(roots).toHaveLength(1);
    const root = roots[0];
    if (root === undefined) throw new Error('no root');
    expect(root.tag).toBe('div');
    expect(attr(root, 'class')).toBe('folio-mermaid');
    expect(attr(root, 'data-source-start')).toBe('3');
    expect(attr(root, 'data-source-end')).toBe('6');
    expect(text(root)).toBe('flowchart TD\n  A["<img src=x onerror=alert(1)>"] --> B');
    expect(elements(root).map((e) => e.tag)).toEqual(['div', 'pre', 'code']);
    expect(violations(r.blocks.map((b) => b.node).filter((n): n is El => n?.t === 'e').map(function convert(e: El): { tag: string; attrs: [string, string][]; children: ReturnType<typeof convert>[] } {
      return { tag: e.tag, attrs: e.attrs.map(([n, v]) => [n, v]), children: e.children.filter((c): c is El => c.t === 'e').map(convert) };
    }), POLICY)).toEqual([]);
    // Not a mermaid fence (the info string is case-sensitive, as in GitHub): a highlighted code block.
    expect(all.some((el) => attr(el, BLOCK_ATTRIBUTE) === 'code')).toBe(true);
  });

  it('cannot be forged from raw HTML', async () => {
    const renderer = new MarkdownRenderer();
    const r = await renderer.renderAsync({ id: 2, text: '<div data-folio-block="mermaid" class="folio-mermaid"><svg onload="x()"><style>*{}</style></svg></div>\n\n<pre><code class="language-mermaid">flowchart TD\nA-->B</code></pre>\n', baseId: null });
    const all = r.blocks.flatMap((b) => elements(b.node));
    expect(all.some((el) => el.tag === 'svg' || el.tag === 'style')).toBe(false);
    // A raw <pre><code class="language-mermaid"> is the same as a fence: a placeholder with its text only.
    for (const root of all.filter((el) => attr(el, BLOCK_ATTRIBUTE) === 'mermaid')) expect(elements(root).map((e) => e.tag)).toEqual(['div', 'pre', 'code']);
  });
});
