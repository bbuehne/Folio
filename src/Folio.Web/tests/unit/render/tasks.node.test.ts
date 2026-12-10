// Task-list marker positions from the worker (folio-7aq.12, ADR 0280): every task checkbox carries the
// UTF-16 offset of its `[ ]` in the exact text the worker parsed, and only real task items do.
import { describe, expect, it } from 'vitest';
import type { LightNode } from '../../../src/render/blocks';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { readFixture } from '../markdown/helpers';

interface Box {
  readonly marker: number | undefined;
  readonly checked: boolean;
  readonly disabled: boolean;
}

function boxes(markdown: string): Box[] {
  const r = new MarkdownRenderer().render({ id: 1, text: markdown, baseId: null });
  expect(r.error).toBeUndefined();
  const out: Box[] = [];
  const walk = (n: LightNode): void => {
    if (n.t !== 'e') return;
    if (n.tag === 'input') {
      const marker = n.attrs.find(([name]) => name === 'data-task-marker')?.[1];
      out.push({ marker: marker === undefined ? undefined : Number(marker), checked: n.attrs.some(([name]) => name === 'checked'), disabled: n.attrs.some(([name]) => name === 'disabled') });
    }

    n.children.forEach(walk);
  };
  for (const block of r.blocks) if (block.node !== undefined) walk(block.node);
  return out;
}

/** The three characters at each marker, in order. */
function markers(markdown: string): string[] {
  return boxes(markdown).map((b) => (b.marker === undefined ? '(none)' : markdown.slice(b.marker, b.marker + 3)));
}

describe('data-task-marker', () => {
  it('points at the [ ] of every task item, bullets and numbers alike', () => {
    const md = '- [ ] a\n- [x] b\n* [X] c\n+ [ ] d\n\n1. [ ] e\n2) [x] f\n';
    expect(markers(md)).toEqual(['[ ]', '[x]', '[X]', '[ ]', '[ ]', '[x]']);
    expect(boxes(md).map((b) => b.checked)).toEqual([false, true, true, false, false, true]);
  });

  it('handles nested lists, loose lists and extra spaces after the bullet', () => {
    const md = '- [ ] parent\n  - [x] child\n    - [ ] grandchild\n\n- [ ]   spaced\n\n- [x] loose\n\n  second paragraph\n';
    expect(markers(md)).toEqual(['[ ]', '[x]', '[ ]', '[ ]', '[x]']);
    const offsets = boxes(md).map((b) => b.marker);
    expect(offsets.at(2)).toBe(md.indexOf('[ ] grandchild'));
  });

  it('handles task items inside blockquotes and lists inside blockquote lists', () => {
    const md = '> - [ ] quoted\n> - [x] quoted done\n>\n> > 1. [ ] doubly quoted\n';
    expect(markers(md)).toEqual(['[ ]', '[x]', '[ ]']);
  });

  it('counts CRLF as two units, like the Monaco model text', () => {
    const md = '# T\r\n\r\n- [ ] one\r\n- [x] two\r\n  - [ ] three\r\n';
    expect(markers(md)).toEqual(['[ ]', '[x]', '[ ]']);
    expect(boxes(md)[1]?.marker).toBe(md.indexOf('[x] two'));
  });

  it('counts UTF-16 units after CJK, emoji and surrogate pairs', () => {
    const md = '日本語のテキスト 😀🎉 paragraph\n\n- [ ] 日本語 😀\n- [x] ok 👍🏽\n\n😀 - [ ] not a task\n';
    expect(markers(md)).toEqual(['[ ]', '[x]']);
    expect(boxes(md)[0]?.marker).toBe(md.indexOf('- [ ]') + 2);
  });

  it('marks nothing for lookalikes: code, inline text, raw HTML and non-task items', () => {
    const md = '```\n- [ ] in code\n```\n\n    - [ ] indented code\n\nText [ ] inline, and -[ ] no space.\n\n- plain\n\n<ul><li class="task-list-item"><input type="checkbox" disabled> raw</li></ul>\n';
    expect(boxes(md).filter((b) => b.marker !== undefined)).toEqual([]);
  });

  it('keeps raw checkboxes disabled and unmarked even when the HTML tries to carry a marker', () => {
    const md = '<input type="checkbox" data-task-marker="0">\n\n- [ ] real\n';
    const found = boxes(md);
    expect(found.filter((b) => b.marker !== undefined)).toHaveLength(1);
    expect(found.every((b) => b.disabled)).toBe(true);
  });

  it('marks every task item of fixtures/markdown/task-lists.md', () => {
    const md = readFixture('task-lists.md');
    expect(markers(md)).toEqual(['[ ]', '[x]', '[X]', '[ ]', '[x]', '[ ]', '[ ]', '[x]', '[ ]', '[x]']);
  });

  it('follows the text: rendering after an edit above gives the new offsets', () => {
    const before = '- [ ] a\n';
    const after = 'x\n\n' + before;
    expect(boxes(before)[0]?.marker).toBe(2);
    expect(boxes(after)[0]?.marker).toBe(5);
  });
});
