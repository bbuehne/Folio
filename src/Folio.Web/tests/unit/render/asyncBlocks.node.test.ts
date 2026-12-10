// The async-block stage in the render worker (ADR 0260, 0262, 0264): math and code rendering, caching,
// the scope allowlists and the XSS corpus for renderer output. Node environment: the stage is DOM-free.
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { beforeAll, describe, expect, it } from 'vitest';
import { AsyncBlockStage } from '../../../src/render/asyncBlocks';
import { BLOCK_ATTRIBUTE, KATEX_CLASSES, sanitizeScopedStyle, scopedAttributeValue } from '../../../src/render/blockPolicy';
import type { LightNode } from '../../../src/render/blocks';
import { grammarFor, HIGHLIGHT_MAX_CHARS } from '../../../src/render/highlight';
import { MarkdownRenderer, type RenderResponse } from '../../../src/render/renderer';
import { readFixture } from '../markdown/helpers';

let renderer: MarkdownRenderer;

beforeAll(async () => {
  renderer = new MarkdownRenderer();
  // Load KaTeX and every grammar the tests use (the worker does this per render through renderAsync).
  await renderer.renderAsync({ id: 0, text: '$x$\n\n```ts\nx\n```\n\n```python\nx\n```\n\n```html\nx\n```\n', baseId: null });
});

function elements(node: LightNode | undefined, out: Extract<LightNode, { t: 'e' }>[] = []): Extract<LightNode, { t: 'e' }>[] {
  if (node?.t !== 'e') return out;
  out.push(node);
  for (const c of node.children) elements(c, out);
  return out;
}

function all(r: RenderResponse): Extract<LightNode, { t: 'e' }>[] {
  return r.blocks.flatMap((b) => elements(b.node));
}

function attr(el: Extract<LightNode, { t: 'e' }>, name: string): string | undefined {
  return el.attrs.find(([n]) => n === name)?.[1];
}

function text(node: LightNode | undefined): string {
  if (node === undefined) return '';
  return node.t === 'x' ? node.text : node.children.map(text).join('');
}

function scopes(r: RenderResponse, kind: string): Extract<LightNode, { t: 'e' }>[] {
  return all(r).filter((el) => attr(el, BLOCK_ATTRIBUTE) === kind);
}

let nextId = 100;
async function render(text: string): Promise<RenderResponse> {
  return renderer.renderAsync({ id: ++nextId, text, baseId: null });
}

describe('math blocks', () => {
  it('renders inline, $$ block and ```math fence through KaTeX', async () => {
    const r = await render('Inline $e^{i\\pi}+1=0$ here.\n\n$$\n\\sqrt{x}\n$$\n\n```math\n\\frac{a}{b}\n```\n');
    const math = scopes(r, 'math');
    expect(math.map((m) => [m.tag, attr(m, 'data-folio-display')])).toEqual([
      ['span', 'inline'],
      ['div', 'block'],
      ['div', 'block'],
    ]);
    expect(math[0] && attr(math[0], 'aria-label')).toBe('e^{i\\pi}+1=0');
    expect(math[1] && attr(math[1], 'data-source-start')).toBe('3');
    const inner = math.flatMap((m) => elements(m));
    expect(inner.some((el) => attr(el, 'class')?.split(' ').includes('katex') === true)).toBe(true);
    // \sqrt draws its sign with an SVG path, kept in the math scope with SVG attribute names.
    const svg = inner.find((el) => el.tag === 'svg');
    expect(svg && attr(svg, 'viewBox')).toMatch(/^0 0 \d+ \d+$/);
    expect(inner.some((el) => el.tag === 'path' && (attr(el, 'd') ?? '').length > 10)).toBe(true);
    expect(r.blockErrors).toBe(0);
    expect(r.asyncBlocks?.math).toBe(3);
  });

  it('the math fixture renders every formula and leaves the prices as text', async () => {
    const r = await render(readFixture('math.md'));
    expect(scopes(r, 'math')).toHaveLength(6);
    expect(r.blockErrors).toBe(0);
    const prices = r.blocks.map((b) => text(b.node)).find((t) => t.includes('A price like'));
    expect(prices).toContain('$5 and $10');
  });

  it('a bad formula becomes an inline error box; the rest of the document still renders', async () => {
    const r = await render('Good $x^2$ and bad $\\frac{a$ and $\\undefinedmacro$.\n\n$$\n\\begin{pmatrix}\n$$\n\nAfter.\n');
    expect(r.blockErrors).toBe(3);
    const errors = scopes(r, 'math').filter((m) => attr(m, 'data-folio-error') === 'true');
    expect(errors).toHaveLength(3);
    expect(errors.every((e) => (attr(e, 'class') ?? '').includes('folio-block-error'))).toBe(true);
    expect(text(errors[1])).toContain('Undefined control sequence');
    expect(text(errors[1])).toContain('\\undefinedmacro');
    expect(r.blocks.map((b) => text(b.node))).toContain('After.');
  });

  it('a formula is rendered once and reused while typing elsewhere (content cache)', async () => {
    const stage = new AsyncBlockStage();
    const own = new MarkdownRenderer(undefined, stage);
    let calls = 0;
    const original = stage.math.render.bind(stage.math);
    stage.math.render = (tex, display) => {
      calls++;
      return original(tex, display);
    };
    const doc = (tail: string): string => `$$\n\\int_0^1 x\\,dx\n$$\n\nInline $a+b$.\n\n${tail}\n`;
    const first = await own.renderAsync({ id: 1, text: doc('typing'), baseId: null });
    expect(calls).toBe(2);
    const second = await own.renderAsync({ id: 2, text: doc('typing more'), baseId: 1 });
    expect(calls).toBe(2);
    // The math blocks keep their keys, so the page reuses its DOM (no node is sent for them).
    expect(second.blocks[0]?.key).toBe(first.blocks[0]?.key);
    expect(second.blocks[0]?.node).toBeUndefined();
    await own.renderAsync({ id: 3, text: doc('x').replace('a+b', 'a-b'), baseId: 2 });
    expect(calls).toBe(3);
  });

  it('macros defined in one formula do not leak into another', async () => {
    const r = await render('$\\gdef\\foo{X}\\foo$ then $\\foo$\n');
    expect(r.blockErrors).toBe(1);
  });
});

describe('code blocks', () => {
  it('highlights a known language with three theme colours per token', async () => {
    const r = await render('```ts\nconst a: number = 1; // note\n```\n');
    const [code] = scopes(r, 'code');
    expect(code?.tag).toBe('pre');
    expect(code && attr(code, 'data-folio-lang')).toBe('ts');
    expect(code && attr(code, 'class')).toBe('folio-code');
    expect(r.asyncBlocks?.highlighted).toBe(1);
    const styled = elements(code).filter((el) => attr(el, 'style') !== undefined);
    expect(styled.length).toBeGreaterThan(3);
    for (const el of styled) expect(attr(el, 'style')).toMatch(/^--sl: #[0-9a-f]{6,8}; --sd: #[0-9a-f]{6,8}; --sh: #[0-9a-f]{6,8}$/);
    // The code element's text is exactly the code.
    expect(text(elements(code).find((el) => el.tag === 'code'))).toBe('const a: number = 1; // note');
  });

  it('every line is a span.line; lines are joined by newlines', async () => {
    const r = await render('```python\ndef f():\n    return 1\n\nprint(f())\n```\n');
    const code = elements(scopes(r, 'code')[0]).find((el) => el.tag === 'code');
    expect(code?.children.filter((c) => c.t === 'e' && attr(c, 'class') === 'line')).toHaveLength(4);
    expect(text(code)).toBe('def f():\n    return 1\n\nprint(f())');
  });

  it.each(['', 'unknownlang', 'cpp', 'nginx', 'ruby'])('language %j renders plain escaped text', async (lang) => {
    const r = await render(`\`\`\`${lang}\n<script>alert(1)</script> & x\n\`\`\`\n`);
    const [code] = scopes(r, 'code');
    expect(elements(code).some((el) => attr(el, 'style') !== undefined)).toBe(false);
    expect(elements(code).map((el) => el.tag).sort()).toEqual(['code', 'pre', 'span']);
    expect(text(code)).toBe('<script>alert(1)</script> & x');
    expect(r.asyncBlocks?.highlighted).toBe(0);
  });

  it('HTML inside a highlighted block stays text', async () => {
    const r = await render('```html\n<img src=x onerror="alert(1)"><script>alert(2)</script>\n```\n');
    const els = elements(scopes(r, 'code')[0]);
    expect(els.every((el) => ['pre', 'code', 'span'].includes(el.tag))).toBe(true);
    expect(els.every((el) => el.attrs.every(([n]) => ['class', 'style', 'data-folio-block', 'data-folio-lang'].includes(n) || n.startsWith('data-source-')))).toBe(true);
    expect(r.asyncBlocks?.highlighted).toBe(1);
  });

  it('a fence language used as a class name cannot inject attributes or classes', async () => {
    const r = await render('```"><img src=x onerror=alert(1)> folio-remote-bar\nx\n```\n');
    const [code] = scopes(r, 'code');
    const els = elements(code);
    expect(els.some((el) => el.tag === 'img')).toBe(false);
    for (const el of els) {
      const cls = attr(el, 'class') ?? '';
      expect(cls).not.toContain('folio-remote-bar');
      expect(cls).not.toContain('"');
    }
  });

  it('a block above the size limit is plain (does not stall the page)', async () => {
    const big = 'let x = 1;\n'.repeat(Math.ceil(HIGHLIGHT_MAX_CHARS / 11) + 10);
    const r = await render(`\`\`\`js\n${big}\`\`\`\n`);
    expect(r.asyncBlocks?.code).toBe(1);
    expect(r.asyncBlocks?.highlighted).toBe(0);
  });

  it('the code fixture: known languages highlighted, unknown plain, no errors', async () => {
    const r = await renderer.renderAsync({ id: ++nextId, text: readFixture('code-blocks.md'), baseId: null });
    expect(r.asyncBlocks?.code).toBe(17);
    expect(r.asyncBlocks?.highlighted).toBe(14);
    expect(r.blockErrors).toBe(0);
  });

  it('resolves fence names and aliases to bundled grammars only', () => {
    expect(grammarFor('TS')).toBe('typescript');
    expect(grammarFor('c#')).toBe('csharp');
    expect(grammarFor('ps1')).toBe('powershell');
    expect(grammarFor('sh')).toBe('shellscript');
    expect(grammarFor('cpp')).toBeNull();
    expect(grammarFor('nginx')).toBeNull();
    expect(grammarFor('__proto__')).toBeNull();
    expect(grammarFor('constructor')).toBeNull();
  });
});

describe('scope allowlists (blockPolicy)', () => {
  it.each([
    ['height: 0.6944em; vertical-align: -0.25em', 'height: 0.6944em; vertical-align: -0.25em'],
    ['top: -3.063em; margin-right: 0.05em', 'top: -3.063em; margin-right: 0.05em'],
    ['color: red', 'color: red'],
    ['color: #cc0000', 'color: #cc0000'],
    ['position: relative', 'position: relative'],
    ['margin: 0 -0.02em', 'margin: 0 -0.02em'],
  ])('math keeps %j', (style, expected) => {
    expect(sanitizeScopedStyle('math', style)).toBe(expected);
  });

  it.each([
    'position: fixed',
    'position: absolute; top: 0',
    'background-image: url(https://x/a.png)',
    'color: expression(alert(1))',
    'color: rgb(1,2,3)',
    'top: 99999em',
    'width: calc(100vw)',
    'color: \\72 ed',
    'z-index: 9',
    'display: none',
    'top: 1em; transform: scale(9)',
    '--sl: #000000',
  ])('math refuses %j', (style) => {
    expect(sanitizeScopedStyle('math', style)).toBeNull();
  });

  it.each(['color: #000000', '--sl: red', '--sl: url(x)', '--x: #000000', 'background: #fff', '--sl: #00000g'])('code refuses %j', (style) => {
    expect(sanitizeScopedStyle('code', style)).toBeNull();
  });

  it('code keeps the three token colours', () => {
    expect(sanitizeScopedStyle('code', '--sl:#24292E;--sd:#e1e4e8;--sh:#ffffff')).toBe('--sl: #24292E; --sd: #e1e4e8; --sh: #ffffff');
  });

  it('refuses URL and handler attributes and app classes in every scope', () => {
    for (const kind of ['math', 'code'] as const) {
      expect(scopedAttributeValue(kind, 'span', 'href', 'https://x', false)).toBeNull();
      expect(scopedAttributeValue(kind, 'span', 'src', 'x.png', false)).toBeNull();
      expect(scopedAttributeValue(kind, 'span', 'onclick', 'alert(1)', false)).toBeNull();
      expect(scopedAttributeValue(kind, 'span', 'id', 'x', false)).toBeNull();
      expect(scopedAttributeValue(kind, 'span', 'class', 'folio-remote-bar folio-code-tools', false)).toBeNull();
      expect(scopedAttributeValue(kind, 'span', BLOCK_ATTRIBUTE, kind, false)).toBeNull(); // only the root opens a scope
    }

    expect(scopedAttributeValue('math', 'svg', 'onload', 'alert(1)', false)).toBeNull();
    expect(scopedAttributeValue('math', 'path', 'd', 'M0 0 L10 10 url(x)', false)).toBeNull();
    expect(scopedAttributeValue('math', 'svg', 'viewBox', '0 0 400000 1080', false)).toBe('0 0 400000 1080');
  });

  it('the KaTeX class list covers every class in the installed katex.css', () => {
    const css = readFileSync(resolve(import.meta.dirname, '../../../node_modules/katex/dist/katex.css'), 'utf8');
    const noUrls = css.replace(/url\([^)]*\)/g, '').replace(/\/\*[\s\S]*?\*\//g, '');
    const classes = new Set([...noUrls.matchAll(/\.([a-zA-Z][a-zA-Z0-9_-]*)/g)].map((m) => m[1] ?? ''));
    const missing = [...classes].filter((c) => !KATEX_CLASSES.has(c));
    expect(missing).toEqual([]);
  });
});

/**
 * KaTeX commands that could create links, images, ids, classes, styles or data attributes. With
 * `trust: false` each renders as error-coloured source; nothing in the output may carry a URL, an id,
 * a document class or a document style.
 */
export const MATH_XSS: readonly string[] = [
  '\\href{javascript:alert(1)}{click}',
  '\\href{https://example.com}{click}',
  '\\url{javascript:alert(1)}',
  '\\includegraphics[height=1em]{https://evil.example/x.png}',
  '\\htmlClass{folio-remote-bar}{x}',
  '\\htmlId{app}{x}',
  '\\htmlStyle{position:fixed;top:0;left:0;width:100vw;height:100vh;background:url(https://evil/)}{x}',
  '\\htmlData{foo=bar}{x}',
  '\\color{red;background:url(x)}{x}',
  '\\textcolor{expression(alert(1))}{x}',
  '\\rule{99999em}{99999em}',
  '\\text{<img src=x onerror=alert(1)>}',
  '\\verb|<script>alert(1)</script>|',
  '\\def\\x{\\x}\\x',
];

describe('math XSS corpus (trust: false, scope allowlist)', () => {
  it.each(MATH_XSS)('%s', async (tex) => {
    const r = await render(`Inline $${tex}$ and block:\n\n$$\n${tex}\n$$\n`);
    for (const el of scopes(r, 'math').flatMap((m) => elements(m))) {
      expect(['span', 'div', 'code', 'svg', 'path', 'line']).toContain(el.tag);
      for (const [name, value] of el.attrs) {
        expect(name).not.toMatch(/^(?:on|href|src|id|xlink)/i);
        // aria-label is the formula's source as text (the accessible name); every other value is checked.
        if (name !== 'aria-label') expect(value).not.toMatch(/javascript:|url\(|expression\(/i);
        if (name === 'class') for (const c of value.split(' ')) expect(KATEX_CLASSES.has(c)).toBe(true);
        if (name === 'style') expect(sanitizeScopedStyle('math', value)).not.toBeNull();
        if (name === 'style') expect(value).not.toMatch(/fixed|100vw/);
      }
    }
  });
});

describe('the document cannot open a scope', () => {
  it('data-folio-block in raw HTML is dropped by the sanitizer', async () => {
    const r = await render(
      '<span data-folio-block="math" class="katex" style="position:fixed;top:0">x</span>\n\n<pre data-folio-block="code" style="--sl:#ff0000"><code>y</code></pre>\n\n<div data-folio-block="code"><svg><path d="M0 0"/></svg></div>\n',
    );
    const els = all(r);
    // The raw <pre><code> has the shape of a code block, so it becomes one (rendered by Folio, like a fence).
    expect(scopes(r, 'math')).toHaveLength(0);
    for (const el of els) {
      expect(el.tag).not.toBe('svg');
      expect(attr(el, 'style') ?? '').not.toMatch(/fixed|--sl: #ff0000/);
      expect((attr(el, 'class') ?? '').split(' ')).not.toContain('katex');
    }
  });
});
