// @vitest-environment jsdom
// Blocks drawn again because a data file or the content policy changed (folio-dw5, folio-azv, ADR 0310 addendum): the block
// host with a scripted renderer, the chart blocks with a scripted backend, and LivePreview around both.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ContentPolicy, RenderCompletedPayload } from '../../../src/bridge/protocol';
import { AsyncBlockHost, BLOCK_STATE_ATTRIBUTE, type Patience } from '../../../src/render/asyncBlockHost';
import { createDataReader, type DataReader, type DataUse } from '../../../src/render/chartData';
import { LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { type ChartBackend, SPEC_ATTRIBUTE, VegaBlocks } from '../../../src/render/vega';
import type { ChartTheme } from '../../../src/render/vegaRender';

const POLICY: ContentPolicy = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };
const UNTITLED: ContentPolicy = { remoteAllowed: false };
const RETRY: Patience = [1000, 2000];
const THEME: ChartTheme = { scheme: 'light', fg: '', muted: '', border: '', font: '' };
const advance = (ms: number): Promise<unknown> => vi.advanceTimersByTimeAsync(ms);
const state = (el: Element | null | undefined): string | null | undefined => el?.getAttribute(BLOCK_STATE_ATTRIBUTE);

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
  document.body.replaceChildren();
});

/**
 * Charts whose spec is `file[,file]`: a render reads each and draws the texts. `files` is the folder; a missing name is refused as the
 * host refuses it. A read or a render takes `readMs` / `drawMs`.
 */
class Charts {
  readonly files: Record<string, string> = { 'a.csv': 'a1', 'b.csv': 'b1' };
  readonly reads: string[] = [];
  policy: ContentPolicy = POLICY;
  theme: ChartTheme = THEME;
  drawMs = 10;
  running = 0;
  mostRunning = 0;
  renders = 0;

  readonly root = document.createElement('div');
  readonly blocks: VegaBlocks;
  readonly host: AsyncBlockHost;

  constructor(root = this.root, timeoutMs = 10_000) {
    const backend: ChartBackend = {
      render: async (request) => {
        this.renders++;
        this.running++;
        this.mostRunning = Math.max(this.mostRunning, this.running);
        try {
          await Promise.resolve(); // the worker asks for data in a later message
          const texts: string[] = [];
          for (const url of request.source.split(',').filter((u) => u !== '')) texts.push(await (request.data as DataReader).read(url));
          await new Promise((r) => setTimeout(r, this.drawMs));
          if (texts.includes('half')) throw new Error('The data could not be parsed.');
          return `<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><text>${texts.join(' ')} ${request.theme.scheme}</text></svg>`;
        } finally {
          this.running--;
        }
      },
      dispose: () => undefined,
    };
    this.blocks = new VegaBlocks({
      root,
      backend,
      readTheme: () => this.theme,
      dataReader: () =>
        createDataReader(this.policy, (url) => {
          this.reads.push(url);
          const text = this.files[url];
          return text === undefined ? Promise.reject(new Error('no such file next to the document')) : Promise.resolve(text);
        }),
    });
    this.host = new AsyncBlockHost({ renderers: [this.blocks.renderer()], timeoutMs });
  }

  add(spec: string): HTMLElement {
    const el = document.createElement('div');
    el.className = 'folio-vega';
    el.setAttribute('data-folio-block', 'vega');
    const pre = document.createElement('pre');
    pre.className = 'folio-vega-source';
    pre.textContent = spec;
    el.append(pre);
    this.root.append(el);
    if (!this.root.isConnected) document.body.append(this.root);
    return el;
  }

  async drawn(...specs: string[]): Promise<HTMLElement[]> {
    const els = specs.map((s) => this.add(s));
    void this.host.run(this.root);
    await advance(this.drawMs);
    this.reads.length = 0;
    this.renders = 0;
    return els;
  }

  /** As the preview asks after a change of `file`. */
  changed(file: string, change?: (draw: () => void) => void): ReturnType<AsyncBlockHost['redraw']> {
    return this.host.redraw(this.root, (use) => (use.files.has(file) ? RETRY : undefined), change);
  }
}

const shown = (el: Element | undefined): string | null | undefined => el?.querySelector(':scope > svg')?.textContent;

describe('AsyncBlockHost.redraw', () => {
  it('draws only the blocks that used the file again, and swaps the drawing inside `change`', async () => {
    const charts = new Charts();
    const [a, b, both, none] = await charts.drawn('a.csv', 'b.csv', 'a.csv,b.csv', '');
    const others = [b, none].map((el) => el?.querySelector('svg'));
    charts.files['a.csv'] = 'a2';
    const seen: (string | null | undefined)[] = [];
    const result = charts.changed('a.csv', (draw) => {
      seen.push(shown(a));
      draw();
      seen.push(shown(a));
    });
    expect([a, b, both, none].map(state)).toEqual(['pending', 'done', 'pending', 'done']);
    expect(shown(a)).toBe('a1 light'); // until the new one is ready
    await advance(10);
    expect(await result).toEqual({ blocks: 2, errors: 0 });
    expect([a, both].map(shown)).toEqual(['a2 light', 'a2 b1 light']);
    expect(seen.slice(0, 2)).toEqual(['a1 light', 'a2 light']);
    expect([b, none].map((el) => el?.querySelector('svg'))).toEqual(others);
    expect([b?.querySelector('svg') === others[0], none?.querySelector('svg') === others[1]]).toEqual([true, true]); // the same elements
    expect(a?.children).toHaveLength(2); // the source and one drawing
    expect(charts.changed('other.csv')).toEqual({ blocks: 0, errors: 0 }); // nothing to wait for
  });

  it('a half-written file never shows an error when a later try is good', async () => {
    const charts = new Charts();
    const [a] = await charts.drawn('a.csv');
    const texts = new Set<string | null | undefined>();
    const observer = new MutationObserver(() => texts.add(a?.textContent));
    observer.observe(a as Element, { childList: true, subtree: true });
    charts.files['a.csv'] = 'half';
    const result = charts.changed('a.csv');
    await advance(1000); // the first try failed
    charts.files['a.csv'] = 'a2';
    expect(shown(a)).toBe('a1 light');
    expect(state(a)).toBe('pending');
    await advance(100);
    expect(await result).toEqual({ blocks: 1, errors: 0 });
    expect(shown(a)).toBe('a2 light');
    observer.disconnect();
    expect([...texts].some((t) => t?.includes('error') === true)).toBe(false);
  });

  it('a deleted file is an error box after the last try, and a chart again when it is back', async () => {
    const charts = new Charts();
    const [a] = await charts.drawn('a.csv');
    delete charts.files['a.csv'];
    const result = charts.changed('a.csv');
    await advance(2900);
    expect(shown(a)).toBe('a1 light');
    await advance(200);
    expect(await result).toEqual({ blocks: 1, errors: 1 });
    expect(charts.reads).toHaveLength(3);
    expect(a?.textContent).toBe('Vega error Folio cannot load data from a.csv: no such file next to the document.'); // no spec in the text
    expect(a?.getAttribute(SPEC_ATTRIBUTE)).toBe('a.csv');

    charts.files['a.csv'] = 'a3';
    const back = charts.changed('a.csv');
    expect(a?.classList.contains('folio-block-error')).toBe(true); // the box stays until the chart is ready
    await advance(10);
    expect(await back).toEqual({ blocks: 1, errors: 0 });
    expect(shown(a)).toBe('a3 light');
    expect(a?.className).toBe('folio-vega');
    for (const name of ['data-folio-error', 'data-folio-page-error', SPEC_ATTRIBUTE]) expect(a?.hasAttribute(name)).toBe(false);
    expect(a?.querySelector('pre')?.textContent).toBe('a.csv');
  });

  it('a file missing at the first draw is an error box at once, and drawn when it appears', async () => {
    const charts = new Charts();
    const [late] = await charts.drawn('late.csv');
    expect(state(late)).toBe('error');
    charts.files['late.csv'] = 'here';
    void charts.changed('late.csv');
    await advance(10);
    expect(shown(late)).toBe('here light');
  });

  it('changes during a draw cost one more draw, never two at a time, and the result waits for it', async () => {
    const charts = new Charts();
    charts.drawMs = 100;
    const [a] = await charts.drawn('a.csv');
    const results = [charts.changed('a.csv')];
    for (let i = 2; i < 8; i++) {
      await advance(10);
      charts.files['a.csv'] = `a${String(i)}`;
      results.push(charts.changed('a.csv'));
    }

    let settled = 0;
    for (const r of results) void Promise.resolve(r).then(() => settled++);
    await advance(50);
    expect(shown(a)).toBe('a1 light'); // the first of the two draws
    expect(settled).toBe(0);
    await advance(100);
    expect(shown(a)).toBe('a7 light');
    expect(settled).toBe(results.length);
    expect([charts.renders, charts.mostRunning]).toEqual([2, 1]);
  });

  it('a change while a try is waited for draws at once', async () => {
    const charts = new Charts();
    const [a] = await charts.drawn('a.csv');
    charts.files['a.csv'] = 'half';
    void charts.changed('a.csv');
    await advance(100);
    charts.files['a.csv'] = 'whole';
    void charts.changed('a.csv');
    await advance(10);
    expect(shown(a)).toBe('whole light');
    await advance(5000);
    expect(charts.renders).toBe(2); // the waiting try is gone
  });

  it('a draw that ran out of time is not tried again', async () => {
    const charts = new Charts(undefined, 1000);
    const [a] = await charts.drawn('a.csv');
    charts.drawMs = 60_000;
    const result = charts.changed('a.csv');
    await advance(1000);
    expect(await result).toEqual({ blocks: 1, errors: 1 });
    expect(a?.textContent).toContain('did not finish rendering within 1 s');
    expect(charts.renders).toBe(1);
  });

  it('a block that left the document, or a reset, ends the tries', async () => {
    const charts = new Charts();
    const [a, b] = await charts.drawn('a.csv', 'b.csv');
    charts.files['a.csv'] = charts.files['b.csv'] = 'half';
    const results = [charts.changed('a.csv'), charts.changed('b.csv')];
    await advance(100);
    a?.remove();
    void charts.host.run(charts.root);
    expect(await results[0]).toEqual({ blocks: 1, errors: 0 });
    expect(charts.host.pending).toBe(1);
    charts.host.reset();
    expect(await results[1]).toEqual({ blocks: 1, errors: 0 });
    await advance(10_000);
    expect(charts.renders).toBe(2);
    expect(shown(b)).toBe('b1 light');
  });

  it('two equal charts read the file once, and never join a render that read it before it changed', async () => {
    const charts = new Charts();
    charts.drawMs = 100;
    const [one, two] = await charts.drawn('a.csv', 'a.csv');
    charts.files['a.csv'] = 'a2';
    void charts.changed('a.csv');
    await advance(50);
    expect(charts.reads).toEqual(['a.csv']);
    charts.files['a.csv'] = 'a3';
    const three = charts.add('a.csv'); // mounted while the render of a2 runs
    void charts.host.run(charts.root);
    await advance(100);
    expect([one, two, three].map(shown)).toEqual(['a2 light', 'a2 light', 'a3 light']);
  });

  it('a copy of a data error box is drawn itself; a copy of another error box stays one', async () => {
    const charts = new Charts();
    const [late] = await charts.drawn('late.csv');
    const copy = late?.cloneNode(true) as HTMLElement;
    charts.root.append(copy);
    expect(await Promise.all([charts.host.run(charts.root), advance(10)]).then(([r]) => r)).toEqual({ blocks: 1, errors: 1 });
    charts.files['late.csv'] = 'here';
    void charts.changed('late.csv');
    await advance(10);
    expect([late, copy].map(shown)).toEqual(['here light', 'here light']);
  });

  it('a theme change during a draw is followed', async () => {
    const charts = new Charts();
    const [a] = await charts.drawn('a.csv');
    void charts.changed('a.csv');
    charts.theme = { ...THEME, scheme: 'dark' };
    await advance(20);
    expect(shown(a)).toBe('a1 dark');
  });

  it('blocks of a renderer without data are left alone', () => {
    const mount = vi.fn();
    const host = new AsyncBlockHost({ renderers: [{ kind: 'code', mount }] });
    const root = document.createElement('div');
    root.innerHTML = '<div data-folio-block="code"></div>';
    void host.run(root);
    expect(host.redraw(root, () => RETRY)).toEqual({ blocks: 0, errors: 0 });
    expect(mount).toHaveBeenCalledTimes(1);
  });
});

describe('LivePreview and data files', () => {
  const chart = (spec: string): string => `\`\`\`vega-lite\n${spec}\n\`\`\`\n`;
  const TEXT = `# One\n\n${chart('a.csv')}\n${chart('b.csv')}\nlast\n`;

  interface Setup {
    readonly charts: Charts;
    readonly preview: LivePreview;
    readonly root: HTMLElement;
    readonly completed: RenderCompletedPayload[];
    readonly told: [string, string[]][];
    readonly pending: boolean[];
    text(value: string): Promise<void>;
  }

  async function setup(policy: ContentPolicy = POLICY): Promise<Setup> {
    const root = document.createElement('div');
    document.body.append(root);
    const charts = new Charts(root);
    charts.policy = policy;
    const renderer = new MarkdownRenderer();
    const backend: RenderBackend = { render: (r) => renderer.renderAsync(r), dispose: () => undefined };
    const completed: RenderCompletedPayload[] = [];
    const told: [string, string[]][] = [];
    const pending: boolean[] = [];
    const preview = new LivePreview({
      root,
      backend,
      emit: (p) => completed.push(p),
      setPending: (p) => pending.push(p),
      asyncBlocks: charts.host,
      reportDataFiles: (docId, urls) => told.push([docId, urls]),
      schedule: (fn) => {
        fn();
      },
    });
    preview.setMode('rendered');
    preview.setContentPolicy('d', policy);
    let version = 1;
    const doc = (text: string): PreviewDocument => ({ docId: 'd', seq: 1, version, languageId: 'markdown', getText: () => text });
    preview.open(doc(TEXT));
    await advance(500);
    return {
      charts,
      preview,
      root,
      completed,
      told,
      pending,
      text: async (value) => {
        version++;
        preview.changed(doc(value));
        await advance(500);
      },
    };
  }

  const blocks = (root: Element): HTMLElement[] => [...root.querySelectorAll<HTMLElement>('[data-folio-block="vega"]')];

  it('says which files the charts use, once, and when that changes', async () => {
    const s = await setup();
    expect(s.told).toEqual([['d', ['a.csv', 'b.csv']]]);
    await s.text(TEXT.replace('last', 'other'));
    expect(s.told).toHaveLength(1);
    await s.text(`# One\n\n${chart('b.csv')}`);
    expect(s.told.at(-1)).toEqual(['d', ['b.csv']]);
    await s.text('no chart');
    expect(s.told.at(-1)).toEqual(['d', []]);
    await s.text('still none');
    expect(s.told).toHaveLength(3);
  });

  it('draws the right chart again without a render, pending meanwhile, and keeps every element', async () => {
    const s = await setup();
    const [a, b] = blocks(s.root);
    const heading = s.root.querySelector('h1');
    const other = b?.querySelector('svg');
    const completed = s.completed.length;
    s.charts.files['a.csv'] = 'a2';
    s.preview.dataFilesChanged('d', ['a.csv']);
    expect(s.pending.at(-1)).toBe(true);
    expect(s.preview.report('d').state).toBe('pending');
    await advance(10);
    expect(s.pending.at(-1)).toBe(false);
    expect(s.preview.report('d').state).toBe('complete');
    expect(blocks(s.root)).toEqual([a, b]);
    expect(shown(a)).toBe('a2 light');
    expect(b?.querySelector('svg')).toBe(other);
    expect(s.root.querySelector('h1')).toBe(heading);
    expect(s.completed).toHaveLength(completed);
    expect(s.told).toHaveLength(1);
  });

  it('counts the error boxes that come and go', async () => {
    const s = await setup();
    delete s.charts.files['a.csv'];
    s.preview.dataFilesChanged('d', ['a.csv']);
    await advance(4000);
    expect(s.preview.report('d').blockErrors).toBe(1);
    expect(s.preview.report('d').problems).toHaveLength(1);
    s.charts.files['a.csv'] = 'a2';
    s.preview.dataFilesChanged('d', ['a.csv']);
    await advance(10);
    expect(s.preview.report('d')).toEqual(expect.objectContaining({ blockErrors: 0, problems: [] }));
  });

  it('ignores another document, and tells the host again when it names a file no chart uses', async () => {
    const s = await setup();
    s.preview.dataFilesChanged('other', ['a.csv']);
    s.preview.dataFilesChanged('d', ['exported.csv']);
    await advance(100);
    expect(s.charts.renders).toBe(2);
    expect(s.told).toEqual([['d', ['a.csv', 'b.csv']], ['d', ['a.csv', 'b.csv']]]);
  });

  it('draws what changed in Raw mode when the preview shows again', async () => {
    const s = await setup();
    s.preview.setMode('raw');
    s.charts.files['a.csv'] = 'a2';
    s.preview.dataFilesChanged('d', ['a.csv']);
    await advance(100);
    expect(s.charts.renders).toBe(2);
    s.preview.setMode('split');
    await advance(10);
    expect(blocks(s.root).map(shown)).toEqual(['a2 light', 'b1 light']);
  });

  it('a change that arrives while an edit is rendered is not lost', async () => {
    const s = await setup();
    s.charts.files['b.csv'] = 'b2';
    const edited = s.text(TEXT.replace('last', 'other'));
    s.preview.dataFilesChanged('d', ['b.csv']);
    await edited;
    expect(blocks(s.root).map(shown)).toEqual(['a1 light', 'b2 light']);
    expect(s.completed.at(-1)).toEqual(expect.objectContaining({ version: 2, blockErrors: 0 }));
  });

  it('a new content policy draws the charts that read data again, error boxes too, before the render completes (folio-azv)', async () => {
    const s = await setup(UNTITLED);
    const [a] = blocks(s.root);
    expect(a?.textContent).toContain('save the document first');
    expect(s.completed.at(-1)?.blockErrors).toBe(2);
    expect(s.told).toEqual([]);

    s.charts.policy = POLICY; // Save As
    s.preview.setContentPolicy('d', POLICY);
    await advance(500);
    expect(blocks(s.root)[0]).toBe(a);
    expect(blocks(s.root).map(shown)).toEqual(['a1 light', 'b1 light']);
    expect(s.completed.at(-1)?.blockErrors).toBe(0);
    expect(s.told).toEqual([['d', ['a.csv', 'b.csv']]]);

    // To another folder without the files: the old folder's data must not stay, and there is nothing to be patient for.
    delete s.charts.files['a.csv'];
    const elsewhere = { ...POLICY, resourceBase: 'https://doc-fedcba9876543210.folio.invalid/' };
    s.charts.policy = elsewhere;
    s.preview.setContentPolicy('d', elsewhere);
    await advance(500);
    expect(blocks(s.root).map(state)).toEqual(['error', 'done']);
    expect(s.completed.at(-1)?.blockErrors).toBe(1);
  });

  it('charts without data are not drawn again by a policy change', async () => {
    const s = await setup();
    await s.text(`${chart('')}\n${chart('a.csv')}`);
    const plain = blocks(s.root)[0]?.querySelector('svg');
    const next = { ...POLICY, remoteAllowed: true };
    s.charts.policy = next;
    s.preview.setContentPolicy('d', next);
    await advance(500);
    expect(blocks(s.root)[0]?.querySelector('svg')).toBe(plain);
    const uses: DataUse[] = s.charts.host.dataUses(s.root);
    expect(uses.map((u) => u.policy)).toEqual([next]);
  });

  it('the bar offers to load remote content when only charts wait for it, and does not blink while typing (folio-s58)', async () => {
    const s = await setup();
    const bar = s.root.querySelector('.folio-remote-bar') as HTMLElement;
    expect(bar.hidden).toBe(true); // the charts of files next to the document wait for nothing
    const url = 'https://example.com/r.csv';
    s.charts.files[url] = 'r1';
    await s.text(`${chart(url)}\n${chart('a.csv')}`);
    expect(bar.hidden).toBe(false);
    expect(bar.textContent).toContain('Remote content is blocked (data of 1 chart).');
    expect(s.charts.reads).not.toContain(url);

    const texts = new Set<string | null>();
    const observer = new MutationObserver(() => texts.add(bar.hidden ? 'hidden' : bar.textContent));
    observer.observe(bar, { attributes: true, childList: true, characterData: true, subtree: true });
    await s.text(`${chart(`${url},`)}\n${chart('a.csv')}`); // another spec: the chart is a new block, drawn anew
    observer.disconnect();
    expect([...texts].some((t) => t === 'hidden')).toBe(false);

    await s.text(`![p](https://example.com/p.png)\n\n${chart(url)}\n${chart(`${url},a.csv`)}`);
    expect(bar.textContent).toContain('Remote content is blocked (1 remote image, data of 2 charts).');

    // Allowed: the bar goes and the chart is drawn.
    const allowed = { ...POLICY, remoteAllowed: true };
    s.charts.policy = allowed;
    s.preview.setContentPolicy('d', allowed);
    await advance(500);
    expect(bar.hidden).toBe(true);
    expect(shown(blocks(s.root)[0])).toBe('r1 light');
  });

  it('a chart that read a local file first is not offered remote data: loading it would not help', async () => {
    const s = await setup();
    await s.text(chart('a.csv,https://example.com/r.csv'));
    expect(s.root.querySelector('.folio-block-error')?.textContent).toContain('remote content is blocked');
    expect((s.root.querySelector('.folio-remote-bar') as HTMLElement).hidden).toBe(true);
  });
});
