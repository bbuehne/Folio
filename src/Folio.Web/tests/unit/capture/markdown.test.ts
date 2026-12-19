// The Markdown the capture surface renders (folio-5ct): each block written so the preview's parser reads back the same node.
import { describe, expect, it } from 'vitest';
import { blocksToMarkdown } from '../../../src/capture/markdown';
import { parse } from '../../../src/markdown';

describe('blocksToMarkdown', () => {
  it('writes formulas, diagrams, charts and maps that parse back as the same nodes, in order', () => {
    const { markdown, written } = blocksToMarkdown([
      { kind: 'math', source: ' \\pi r^2 ', display: false },
      { kind: 'math', source: '\\int_0^1 x\\,dx', display: true },
      { kind: 'mermaid', source: 'graph TD\n  A --> B\n', display: true },
      { kind: 'vega', source: '{"mark": "bar"}', display: true, language: 'vega-lite' },
      { kind: 'map', source: '{"type": "Point", "coordinates": [0, 0]}\n', display: true, language: 'topojson' },
      { kind: 'map', source: '{}', display: true },
    ]);
    expect(written).toEqual([true, true, true, true, true, true]);
    const nodes = parse(markdown).tree.children.map((n) => {
      if (n.type === 'paragraph') return n.children.map((c) => [c.type, 'value' in c ? c.value : '']);
      return [n.type, 'lang' in n ? n.lang : null, 'value' in n ? n.value : ''];
    });
    expect(nodes).toEqual([
      [['inlineMath', '\\pi r^2']],
      ['math', null, '\\int_0^1 x\\,dx'],
      ['code', 'mermaid', 'graph TD\n  A --> B'],
      ['code', 'vega-lite', '{"mark": "bar"}'],
      ['code', 'topojson', '{"type": "Point", "coordinates": [0, 0]}'],
      ['code', 'geojson', '{}'],
    ]);
  });

  it('keeps a fence inside a diagram source from closing its block', () => {
    const source = 'graph TD\n  A["```"] --> B\n```\nnot code';
    const { markdown } = blocksToMarkdown([{ kind: 'mermaid', source, display: true }]);
    const [only, ...rest] = parse(markdown).tree.children;
    expect(rest).toEqual([]);
    expect(only?.type === 'code' ? only.value : undefined).toBe(source);
  });

  it('leaves out an empty formula and an unknown kind', () => {
    const { markdown, written } = blocksToMarkdown([
      { kind: 'math', source: '  ', display: true },
      { kind: 'chart', source: 'x', display: true },
    ]);
    expect(written).toEqual([false, false]);
    expect(markdown).toBe('');
  });
});
