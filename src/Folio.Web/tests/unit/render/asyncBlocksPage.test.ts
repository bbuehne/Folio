// @vitest-environment jsdom
// The page side of async blocks (ADR 0260): the scoped build and DOMPurify pass over math and code
// blocks, hostile scoped light trees, AsyncBlockHost, the code toolbar and LivePreview's settle wait.
// jsdom, not happy-dom: DOMPurify refuses to sanitize in place under happy-dom 21 (see patch.test.ts).
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import type { ContentPolicy, RenderCompletedPayload } from '../../../src/bridge/protocol';
import { AsyncBlockHost, BLOCK_STATE_ATTRIBUTE, type PageBlockRenderer } from '../../../src/render/asyncBlockHost';
import { KATEX_CLASSES, SVG_NAMESPACE } from '../../../src/render/blockPolicy';
import type { LightNode } from '../../../src/render/blocks';
import { CodeTools, LINE_NUMBERS_CLASS, LINE_NUMBERS_STORAGE_KEY } from '../../../src/render/pageBlocks';
import { buildNode } from '../../../src/render/patch';
import { LivePreview, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';

const POLICY: ContentPolicy = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };
const el = (tag: string, attrs: [string, string][], children: LightNode[] = []): LightNode => ({ t: 'e', tag, attrs, children });
const txt = (text: string): LightNode => ({ t: 'x', text });

let renderer: MarkdownRenderer;
beforeAll(async () => {
  renderer = new MarkdownRenderer();
  await renderer.renderAsync({ id: 0, text: '$x$\n\n```ts\nx\n```\n', baseId: null });
});

function mount(r: RenderResponse): HTMLElement {
  const root = document.createElement('div');
  for (const b of r.blocks) if (b.node !== undefined) root.append(buildNode(document, b.node, POLICY));
  document.body.replaceChildren(root);
  return root;
}

afterEach(() => {
  vi.useRealTimers();
});

describe('scoped build of worker output', () => {
  it('a formula keeps its KaTeX classes, styles and SVG (in the SVG namespace)', async () => {
    const root = mount(await renderer.renderAsync({ id: 1, text: 'A $\\sqrt{x^2}$ b\n\n$$\n\\frac{1}{2}\n$$\n', baseId: null }));
    const inline = root.querySelector('span.folio-math-inline');
    expect(inline?.getAttribute('data-folio-block')).toBe('math');
    expect(inline?.querySelector('.katex-html')).not.toBeNull();
    const svg = inline?.querySelector('svg');
    expect(svg?.namespaceURI).toBe(SVG_NAMESPACE);
    expect(svg?.getAttribute('viewBox')).toMatch(/^0 0 /);
    expect(svg?.querySelector('path')?.namespaceURI).toBe(SVG_NAMESPACE);
    expect(root.querySelector('.vlist [style]')?.getAttribute('style')).toMatch(/height|top/);
    expect(root.querySelector('div.folio-math-display .katex-display')).not.toBeNull();
    for (const node of root.querySelectorAll('[class]')) {
      for (const c of node.classList) if (!['folio-markdown'].includes(c)) expect(KATEX_CLASSES.has(c) || c.length === 0, c).toBe(true);
    }
  });

  it('a highlighted block keeps its token colours and its text', async () => {
    const root = mount(await renderer.renderAsync({ id: 2, text: '```ts\nconst x = "<b>";\n```\n', baseId: null }));
    const pre = root.querySelector('pre.folio-code');
    expect(pre?.getAttribute('data-folio-block')).toBe('code');
    expect(pre?.querySelector('code')?.textContent).toBe('const x = "<b>";');
    expect(pre?.querySelector('b')).toBeNull();
    const token = pre?.querySelector('span[style]');
    expect(token?.getAttribute('style')).toMatch(/^--sl: #[0-9a-f]+; --sd: #[0-9a-f]+; --sh: #[0-9a-f]+$/i);
  });
});

describe('hostile scoped light trees (worker bypassed)', () => {
  const build = (node: LightNode): HTMLElement => {
    const root = document.createElement('div');
    root.append(buildNode(document, node, POLICY));
    return root;
  };

  it('drops what a scope does not allow: links, scripts, images, handlers, ids, app classes, unsafe styles', () => {
    const root = build(
      el('span', [['data-folio-block', 'math'], ['class', 'folio-math katex'], ['onclick', 'window.__pwned=1']], [
        el('a', [['href', 'javascript:window.__pwned=1']], [txt('link')]),
        el('script', [], [txt('window.__pwned=1')]),
        el('img', [['src', 'https://evil.test/x.png']]),
        el('span', [['class', 'mord folio-remote-bar'], ['id', 'app'], ['style', 'position: fixed; top: 0']], [txt('a')]),
        el('span', [['class', 'mord'], ['style', 'background-image: url(https://evil.test/)']], [txt('b')]),
        el('span', [['class', 'mord'], ['data-folio-block', 'code']], [txt('c')]),
        el('svg', [['onload', 'window.__pwned=1'], ['width', '1em']], [
          el('path', [['d', 'M0 0 L1 1']]),
          el('foreignObject', [], [el('iframe', [['src', 'https://evil.test/']])]),
          el('use', [['href', '#x']]),
          el('animate', [['attributeName', 'href'], ['to', 'javascript:alert(1)']]),
        ]),
      ]),
    );
    const html = root.innerHTML;
    expect(html).not.toMatch(/<a|<script|<img|onclick|onload|javascript|folio-remote-bar|id="app"|fixed|url\(|foreignObject|iframe|<use|<animate/i);
    const scope = root.firstElementChild;
    expect(scope?.getAttribute('data-folio-block')).toBe('math');
    expect(scope?.querySelectorAll('[data-folio-block]')).toHaveLength(0);
    expect(root.querySelector('path')?.getAttribute('d')).toBe('M0 0 L1 1');
    expect(root.textContent).toContain('a');
  });

  it('a code scope refuses everything but token spans', () => {
    const root = build(
      el('pre', [['data-folio-block', 'code'], ['class', 'folio-code']], [
        el('code', [], [
          el('span', [['class', 'line']], [el('span', [['style', '--sl: #ff0000; color: red']], [txt('x')])]),
          el('svg', [], [el('path', [['d', 'M0 0']])]),
          el('span', [['class', 'katex']], [txt('y')]),
          el('span', [['style', '--sl: #00ff00; --sd: #000000; --sh: #ffffff']], [txt('z')]),
        ]),
      ]),
    );
    expect(root.querySelector('svg')).toBeNull();
    expect(root.querySelector('.katex')).toBeNull();
    const styled = [...root.querySelectorAll('[style]')].map((n) => n.getAttribute('style'));
    expect(styled).toEqual(['--sl: #00ff00; --sd: #000000; --sh: #ffffff']);
  });

  it('an unknown scope kind is removed with its content', () => {
    const root = build(el('div', [], [el('div', [['data-folio-block', 'iframe']], [el('iframe', [['src', 'https://evil.test/']])]), txt('kept')]));
    expect(root.innerHTML).not.toMatch(/iframe|data-folio-block/);
    expect(root.textContent).toBe('kept');
  });
});

describe('AsyncBlockHost', () => {
  const block = (kind: string, attrs: Record<string, string> = {}): HTMLElement => {
    const b = document.createElement('div');
    b.setAttribute('data-folio-block', kind);
    for (const [k, v] of Object.entries(attrs)) b.setAttribute(k, v);
    return b;
  };

  it('is synchronous when nothing waits, and mounts each element once', () => {
    let mounts = 0;
    const host = new AsyncBlockHost({ renderers: [{ kind: 'code', mount: () => { mounts++; } }] });
    const root = document.createElement('div');
    root.append(block('code'), block('math'));
    expect(host.run(root)).toEqual({ blocks: 1, errors: 0 });
    expect(host.run(root)).toEqual({ blocks: 0, errors: 0 });
    expect(mounts).toBe(1);
    expect(root.firstElementChild?.getAttribute(BLOCK_STATE_ATTRIBUTE)).toBe('done');
    root.append(root.firstElementChild?.cloneNode(true) as Node); // a clone (patch.ts duplicates) is a new element
    expect(host.run(root)).toEqual({ blocks: 1, errors: 0 });
    expect(mounts).toBe(2);
  });

  it('exposes pending and settles; a rejection or a timeout becomes an error box', async () => {
    vi.useFakeTimers();
    let release: () => void = () => undefined;
    const renderers: PageBlockRenderer[] = [
      { kind: 'wait', mount: () => new Promise<void>((r) => (release = r)) },
      { kind: 'fail', mount: () => Promise.reject(new Error('bad spec')) },
      { kind: 'hang', mount: () => new Promise<void>(() => undefined) },
      {
        kind: 'throw',
        mount: () => {
          throw new Error('sync <b>boom</b>');
        },
      },
    ];
    const host = new AsyncBlockHost({ renderers, timeoutMs: 1000 });
    const root = document.createElement('div');
    root.append(block('wait'), block('fail'), block('hang'), block('throw'));
    const run = host.run(root);
    expect(run).toBeInstanceOf(Promise);
    expect(host.pending).toBe(3);
    let settled = false;
    void host.whenSettled().then(() => (settled = true));
    release();
    await vi.advanceTimersByTimeAsync(999);
    expect(settled).toBe(false);
    await vi.advanceTimersByTimeAsync(1);
    expect(await run).toEqual({ blocks: 4, errors: 3 });
    expect(settled).toBe(true);
    expect(host.pending).toBe(0);
    const [wait, fail, hang, thrown] = [...root.children];
    expect(wait?.getAttribute(BLOCK_STATE_ATTRIBUTE)).toBe('done');
    expect(fail?.textContent).toBe('Fail error bad spec');
    expect(hang?.textContent).toContain('did not finish rendering within 1 s');
    expect(thrown?.querySelector('b')).toBeNull(); // the message is text
    expect(thrown?.classList.contains('folio-block-error')).toBe(true);
  });

  it('skips the worker error boxes (already counted by the worker)', () => {
    let mounts = 0;
    const host = new AsyncBlockHost({ renderers: [{ kind: 'math', mount: () => { mounts++; } }] });
    const root = document.createElement('div');
    root.append(block('math', { 'data-folio-error': 'true' }));
    expect(host.run(root)).toEqual({ blocks: 1, errors: 0 });
    expect(mounts).toBe(0);
  });

  it('mountWithin mounts the blocks in the given nodes now; the next run counts them and mounts the rest (folio-kwn)', async () => {
    const mounted: string[] = [];
    let release: () => void = () => undefined;
    const host = new AsyncBlockHost({
      renderers: [
        { kind: 'code', mount: (e) => void mounted.push(e.id) },
        { kind: 'wait', mount: (e) => (mounted.push(e.id), new Promise<void>((r) => (release = r))) },
      ],
    });
    const root = document.createElement('div');
    const first = document.createElement('section');
    first.append(Object.assign(block('code'), { id: 'a' }), Object.assign(block('wait'), { id: 'b' }));
    const self = Object.assign(block('code'), { id: 'c' }); // a node that is itself a block
    const later = Object.assign(block('code'), { id: 'd' });
    root.append(first, self, later, document.createTextNode('text'));
    host.mountWithin([first, self, root.lastChild as Node]);
    expect(mounted).toEqual(['a', 'b', 'c']);
    expect(host.pending).toBe(1);
    const run = host.run(root);
    expect(mounted).toEqual(['a', 'b', 'c', 'd']); // each element once
    expect(run).toBeInstanceOf(Promise); // waits for the block mountWithin started
    release();
    expect(await run).toEqual({ blocks: 4, errors: 0 });
    expect(host.run(root)).toEqual({ blocks: 0, errors: 0 }); // counted once
  });

  it('drops carried blocks that left the document: the next run does not wait for them or count their timeout (folio-as6)', async () => {
    vi.useFakeTimers();
    const host = new AsyncBlockHost({
      renderers: [
        { kind: 'wait', mount: () => new Promise<void>(() => undefined) }, // never settles
        { kind: 'code', mount: () => undefined },
      ],
      timeoutMs: 10_000,
    });
    // A progressive first render mounts its first batch early, then is cancelled; the content is replaced.
    const stale = document.createElement('div');
    stale.append(Object.assign(block('wait'), { id: 'stale' }));
    host.mountWithin([...stale.childNodes]);
    expect(host.pending).toBe(1);
    // The next render's content has its own, quickly settled block.
    const next = document.createElement('div');
    next.append(Object.assign(block('code'), { id: 'fresh' }));
    // Settles at once: no promise to wait 10 s for, and nothing from the stale block.
    expect(host.run(next)).toEqual({ blocks: 1, errors: 0 });
    await vi.advanceTimersByTimeAsync(10_001); // the stale block's own timeout runs out unobserved
    expect(host.run(next)).toEqual({ blocks: 0, errors: 0 });
  });

  it('reset forgets what mountWithin mounted since the last run', () => {
    const host = new AsyncBlockHost({ renderers: [{ kind: 'code', mount: () => undefined }] });
    const root = document.createElement('div');
    root.append(block('code'));
    host.mountWithin([...root.childNodes]);
    host.reset();
    expect(host.run(document.createElement('div'))).toEqual({ blocks: 0, errors: 0 });
  });
});

describe('CodeTools', () => {
  async function setup(options: { clipboard?: { writeText(t: string): Promise<void> }; stored?: string } = {}): Promise<{ root: HTMLElement; tools: CodeTools; storage: Map<string, string> }> {
    const storage = new Map<string, string>(options.stored === undefined ? [] : [[LINE_NUMBERS_STORAGE_KEY, options.stored]]);
    const root = mount(await renderer.renderAsync({ id: 3, text: '```ts\nlet a = 1;\nlet b = 2;\n```\n\n```\nplain\n```\n', baseId: null }));
    const tools = new CodeTools({ root, clipboard: options.clipboard, storage: { getItem: (k) => storage.get(k) ?? null, setItem: (k, v) => storage.set(k, v) } });
    const host = new AsyncBlockHost({ renderers: [tools.renderer()] });
    expect(host.run(root)).toEqual({ blocks: 2, errors: 0 });
    return { root, tools, storage };
  }

  it('adds a toolbar with no text nodes; the code text is unchanged', async () => {
    const { root } = await setup();
    const pre = root.querySelector('pre.folio-code');
    const bar = pre?.querySelector(':scope > .folio-code-tools');
    expect(bar?.querySelectorAll('button')).toHaveLength(2);
    expect(bar?.textContent).toBe('');
    expect(pre?.querySelector('code')?.textContent).toBe('let a = 1;\nlet b = 2;');
  });

  it('copies exactly the code through the async clipboard', async () => {
    const written: string[] = [];
    const { root, tools } = await setup({ clipboard: { writeText: (t) => (written.push(t), Promise.resolve()) } });
    (root.querySelector('[data-folio-code-action="copy"]') as HTMLButtonElement).click();
    await vi.waitFor(() => { expect(tools.lastCopied).toBe('let a = 1;\nlet b = 2;'); });
    expect(written).toEqual(['let a = 1;\nlet b = 2;']);
    expect(root.querySelector('[data-folio-code-action="copy"]')?.getAttribute('data-folio-copied')).toBe('true');
  });

  it('falls back to execCommand when the async clipboard is refused', async () => {
    const exec = vi.fn((command: string) => command === 'copy');
    Object.defineProperty(document, 'execCommand', { value: exec, configurable: true });
    const { root, tools } = await setup({ clipboard: { writeText: () => Promise.reject(new Error('NotAllowedError')) } });
    const buttons = root.querySelectorAll<HTMLButtonElement>('[data-folio-code-action="copy"]');
    buttons[1]?.click();
    await vi.waitFor(() => { expect(tools.lastCopied).toBe('plain'); });
    expect(exec).toHaveBeenCalledWith('copy');
    expect(document.querySelector('textarea')).toBeNull();
  });

  it('the line-number toggle is page-wide and remembered', async () => {
    const { root, storage } = await setup();
    expect(root.classList.contains(LINE_NUMBERS_CLASS)).toBe(false);
    (root.querySelector('[data-folio-code-action="lines"]') as HTMLButtonElement).click();
    expect(root.classList.contains(LINE_NUMBERS_CLASS)).toBe(true);
    expect([...root.querySelectorAll('[data-folio-code-action="lines"]')].map((b) => b.getAttribute('aria-pressed'))).toEqual(['true', 'true']);
    expect(storage.get(LINE_NUMBERS_STORAGE_KEY)).toBe('1');
    const again = await setup({ stored: '1' });
    expect(again.root.classList.contains(LINE_NUMBERS_CLASS)).toBe(true);
  });
});

describe('LivePreview with async blocks', () => {
  class Backend implements RenderBackend {
    render(request: RenderRequest): Promise<RenderResponse> {
      return renderer.renderAsync(request);
    }
    dispose(): void {}
  }

  it('stays pending until the page renderers settle, then reports render.completed with their errors', async () => {
    let release: (ok: boolean) => void = () => undefined;
    const host = new AsyncBlockHost({
      renderers: [{ kind: 'math', mount: () => new Promise<void>((res, rej) => (release = (ok) => { if (ok) res(); else rej(new Error('fonts')); })) }],
    });
    const root = document.createElement('div');
    document.body.replaceChildren(root);
    const completed: RenderCompletedPayload[] = [];
    const pending: boolean[] = [];
    const preview = new LivePreview({ root, backend: new Backend(), emit: (p) => completed.push(p), setPending: (p) => pending.push(p), asyncBlocks: host, schedule: (fn) => { fn(); } });
    preview.setMode('rendered');
    preview.open({ docId: 'd', seq: 1, version: 1, languageId: 'markdown', getText: () => 'Bad $\\frac{a$ good $x$.\n' });
    await vi.waitFor(() => { expect(root.querySelector('.folio-math')).not.toBeNull(); });
    expect(completed).toEqual([]);
    expect(pending.at(-1)).toBe(true);
    release(false);
    await vi.waitFor(() => { expect(completed).toHaveLength(1); });
    // One worker error (the bad formula) and one page error (the rejected mount).
    expect(completed[0]).toEqual(expect.objectContaining({ docId: 'd', version: 1, blockErrors: 2 }));
    expect(pending.at(-1)).toBe(false);
    preview.dispose();
  });
});
