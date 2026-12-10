import type { Element, Root as HastRoot } from 'hast';
import { describe, expect, it } from 'vitest';
import { hastToHtml, parse, renderToHtml, serialize, toHast } from '../../../src/markdown';
import { readFixture, withoutPositions } from './helpers';

function elements(tree: HastRoot): Element[] {
  const found: Element[] = [];
  const walk = (node: HastRoot | Element): void => {
    for (const child of node.children) {
      if (child.type === 'element') {
        found.push(child);
        walk(child);
      }
    }
  };
  walk(tree);
  return found;
}

describe('data-source attributes', () => {
  it('marks block elements with start/end lines and offsets', () => {
    const source = '# Title\n\nPara one\nline two\n\n- a\n- b\n';
    expect(renderToHtml(source)).toBe(
      [
        '<h1 id="user-content-title" data-source-start="1" data-source-end="1" data-source-offset-start="0" data-source-offset-end="7">Title</h1>',
        '<p data-source-start="3" data-source-end="4" data-source-offset-start="9" data-source-offset-end="26">Para one\nline two</p>',
        '<ul data-source-start="6" data-source-end="7" data-source-offset-start="28" data-source-offset-end="35">',
        '<li data-source-start="6" data-source-end="6" data-source-offset-start="28" data-source-offset-end="31">a</li>',
        '<li data-source-start="7" data-source-end="7" data-source-offset-start="32" data-source-offset-end="35">b</li>',
        '</ul>',
      ].join('\n'),
    );
  });

  it('does not mark inline elements', () => {
    const output = renderToHtml('A *b* `c` [d](e) H~2~O ==m==');
    expect(output).toMatch(/^<p data-source-start="1"/);
    expect(output.match(/data-source-start/g)).toHaveLength(1);
  });

  it('marks every task item so its source can be found for write-back', () => {
    const source = readFixture('task-lists.md');
    const tasks = elements(toHast(parse(source).tree)).filter(
      (el) => el.tagName === 'li' && String(el.properties.className) === 'task-list-item',
    );
    expect(tasks).toHaveLength(10);
    for (const task of tasks) {
      const start = Number(task.properties.dataSourceOffsetStart);
      const end = Number(task.properties.dataSourceOffsetEnd);
      expect(source.slice(start, end)).toMatch(/^([-*+]|\d+\.) \[[ xX]\] /);
    }
  });

  it('marks alerts, tables rows, code blocks, rules and definition lists', () => {
    const source = '> [!TIP]\n> t\n\n| a |\n|---|\n| b |\n\n```js\nx\n```\n\n---\n\nT\n: d\n';
    const tags = elements(toHast(parse(source).tree))
      .filter((el) => el.properties.dataSourceStart !== undefined)
      .map((el) => `${el.tagName}:${String(el.properties.dataSourceStart)}`);
    expect(tags).toEqual(['div:1', 'p:1', 'table:4', 'tr:4', 'tr:6', 'pre:8', 'hr:12', 'dl:14', 'dt:14', 'dd:15']);
  });

  it('can be switched off', () => {
    expect(renderToHtml('# A', { sourcePositions: false })).toBe('<h1 id="user-content-a">A</h1>');
  });
});

describe('raw HTML policy (sanitization seam)', () => {
  const source = 'Hi <span style="color:red">red</span>.\n\n<script>alert(1)</script>\n';

  it('drops raw HTML by default', () => {
    expect(renderToHtml(source, { sourcePositions: false })).toBe('<p>Hi red.</p>');
  });

  it("keeps raw HTML verbatim, unsanitized, only with rawHtml: 'keep'", () => {
    expect(renderToHtml(source, { rawHtml: 'keep', sourcePositions: false })).toBe(
      '<p>Hi <span style="color:red">red</span>.</p>\n<script>alert(1)</script>',
    );
  });

  it('escapes raw nodes when the hast is stringified without keep', () => {
    const hast = toHast(parse(source).tree, { rawHtml: 'keep', sourcePositions: false });
    expect(hastToHtml(hast)).toContain('&#x3C;script>');
  });

  it('runs caller hast transforms last, in order, on the finished tree', () => {
    const seen: string[] = [];
    const output = renderToHtml('# T\n\n[x](javascript:alert(1))', {
      hastTransforms: [
        (tree) => {
          const link = elements(tree).find((el) => el.tagName === 'a');
          seen.push(`first:${String(link?.properties.href)}:${String(elements(tree)[0]?.properties.dataSourceStart)}`);
          if (link) delete link.properties.href;
        },
        (tree) => {
          seen.push(`second:${String(elements(tree).find((el) => el.tagName === 'a')?.properties.href)}`);
        },
      ],
    });
    expect(seen).toEqual(['first:javascript:alert(1):1', 'second:undefined']);
    expect(output).toContain('<a>x</a>');
  });
});

describe('purity', () => {
  it('does not mutate the mdast it renders', () => {
    const { tree } = parse(readFixture('kitchen-sink.md'));
    const before = JSON.stringify(tree);
    toHast(tree);
    expect(JSON.stringify(tree)).toBe(before);
  });

  it('renders the same tree the same way twice', () => {
    const { tree } = parse(readFixture('kitchen-sink.md'));
    expect(hastToHtml(toHast(tree))).toBe(hastToHtml(toHast(tree)));
  });

  it('leaves the alert marker in the mdast so serialize keeps the alert', () => {
    const { tree } = parse('> [!NOTE]\n> body\n');
    toHast(tree);
    expect(serialize(tree)).toBe('> \\[!NOTE]\n> body\n');
    expect(withoutPositions(parse(serialize(tree)).tree)).toEqual(withoutPositions(tree));
  });
});
