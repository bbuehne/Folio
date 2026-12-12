// @vitest-environment jsdom
// jsdom, not happy-dom: the preview builds blocks through DOMPurify (ADR 0230), which refuses to sanitize
// in place under happy-dom 21 (see patch.test.ts).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RenderCompletedPayload } from '../../../src/bridge/protocol';
import { DEBOUNCE_MS, DEFAULT_PREVIEW_THRESHOLD_BYTES, exceedsUtf8Bytes, LivePreview, type PreviewDocument, type PreviewOptions, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';
import { PageRenderTracker } from '../../../src/renderState';

/** The real renderer behind promises the test resolves (or rejects) when it wants. */
class ManualBackend implements RenderBackend {
  readonly renderer = new MarkdownRenderer();
  readonly requests: RenderRequest[] = [];
  readonly #waiting: { request: RenderRequest; resolve: (r: RenderResponse) => void; reject: (e: Error) => void }[] = [];
  disposed = false;

  render(request: RenderRequest): Promise<RenderResponse> {
    this.requests.push(request);
    return new Promise((resolve, reject) => this.#waiting.push({ request, resolve, reject }));
  }

  get inFlight(): number {
    return this.#waiting.length;
  }

  /** Answers the oldest request. */
  async answer(): Promise<void> {
    const next = this.#waiting.shift();
    if (next === undefined) throw new Error('nothing in flight');
    next.resolve(this.renderer.render(next.request));
    await Promise.resolve();
    await Promise.resolve();
  }

  async fail(message: string): Promise<void> {
    const next = this.#waiting.shift();
    if (next === undefined) throw new Error('nothing in flight');
    next.reject(new Error(message));
    await Promise.resolve();
    await Promise.resolve();
  }

  dispose(): void {
    this.disposed = true;
  }
}

interface Setup {
  root: HTMLElement;
  backend: ManualBackend;
  preview: LivePreview;
  completed: RenderCompletedPayload[];
  pending: boolean[];
  storage: Map<string, string>;
}

function setup(extra: Partial<Pick<PreviewOptions, 'openLink' | 'requestRemote' | 'toggleTask'>> = {}): Setup {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const backend = new ManualBackend();
  const completed: RenderCompletedPayload[] = [];
  const pending: boolean[] = [];
  const storage = new Map<string, string>();
  const preview = new LivePreview({
    root,
    backend,
    emit: (p) => completed.push(p),
    setPending: (p) => pending.push(p),
    storage: { getItem: (k) => storage.get(k) ?? null, setItem: (k, v) => storage.set(k, v) },
    ...extra,
    schedule: (fn) => {
      fn();
    },
  });
  return { root, backend, preview, completed, pending, storage };
}

function doc(text: string, version = 1, seq = 1, docId = 'd1', languageId = 'markdown'): PreviewDocument {
  return { docId, seq, version, languageId, getText: () => text };
}

const content = (root: HTMLElement): HTMLElement => root.querySelector('.folio-markdown') as HTMLElement;
const notice = (root: HTMLElement): HTMLElement => root.querySelector('.folio-preview-notice') as HTMLElement;

beforeEach(() => {
  vi.useFakeTimers();
  // jsdom never loads images, so `complete` stays false for any image with a source and the preview would wait for
  // it (ADR 0320). These tests are about rendering, not loading: treat images as loaded. imageSettle.test.ts covers waiting.
  Object.defineProperty(HTMLImageElement.prototype, 'complete', { configurable: true, get: () => true });
});

afterEach(() => {
  vi.useRealTimers();
  Reflect.deleteProperty(HTMLImageElement.prototype, 'complete');
});

describe('LivePreview', () => {
  it('renders nothing in raw mode and is never pending there', async () => {
    const { backend, preview, pending } = setup();
    preview.open(doc('# hi\n'));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(0);
    expect(pending).toEqual([]);
  });

  it('renders when shown, reports render.completed for the seq and version, and stops being pending', async () => {
    const { root, backend, preview, completed, pending } = setup();
    preview.open(doc('# Title\n\ntext\n', 4, 2));
    preview.setMode('rendered');
    expect(pending).toEqual([true]);
    await vi.runAllTimersAsync();
    expect(backend.requests).toEqual([{ id: 1, text: '# Title\n\ntext\n', baseId: null, policy: { remoteAllowed: false } }]);
    await backend.answer();
    expect(content(root).querySelector('h1')?.textContent).toBe('Title');
    expect(completed).toEqual([expect.objectContaining({ docId: 'd1', seq: 2, version: 4, blockErrors: 0 })]);
    expect(pending).toEqual([true, false]);
    expect(root.dataset['folioPreviewVersion']).toBe('4');
  });

  it('coalesces edits: one render in flight, completed only for the newest version', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('split');
    preview.open(doc('a\n', 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(completed.map((c) => c.version)).toEqual([1]);

    preview.changed(doc('ab\n', 2));
    expect(backend.requests).toHaveLength(1); // not synchronously: after the current task
    await vi.advanceTimersByTimeAsync(DEBOUNCE_MS);
    expect(backend.requests).toHaveLength(2);
    expect(backend.requests[1]?.baseId).toBe(1);

    // Two more edits while version 2 renders: no second request until it returns.
    preview.changed(doc('abc\n', 3));
    preview.changed(doc('abcd\n', 4));
    await vi.runAllTimersAsync();
    expect(backend.inFlight).toBe(1);
    await backend.answer(); // version 2: applied, but not complete
    expect(content(root).textContent).toBe('ab');
    expect(completed.map((c) => c.version)).toEqual([1]);
    await vi.runAllTimersAsync();
    expect(backend.requests.at(-1)?.text).toBe('abcd\n');
    await backend.answer();
    expect(content(root).textContent).toBe('abcd');
    expect(completed.map((c) => c.version)).toEqual([1, 4]);
  });

  it('batches the edits of one task into one render of the newest text', async () => {
    const { backend, preview } = setup();
    preview.setMode('split');
    preview.open(doc('a\n', 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    preview.changed(doc('ab\n', 2));
    preview.changed(doc('abc\n', 3));
    await vi.runAllTimersAsync();
    expect(backend.requests.map((r) => r.text)).toEqual(['a\n', 'abc\n']);
  });

  it('drops a result for a document that is no longer open', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('old document\n', 1, 1, 'a'));
    await vi.runAllTimersAsync();
    preview.closed();
    preview.open(doc('new document\n', 1, 2, 'b'));
    await backend.answer(); // the answer for 'a'
    expect(content(root).textContent).toBe('');
    expect(completed).toEqual([]);
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(content(root).textContent).toBe('new document');
    expect(completed).toEqual([expect.objectContaining({ docId: 'b', seq: 2 })]);
  });

  it('keeps and patches the DOM across a reopen of the same document', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('one\n\ntwo\n', 1, 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    const first = content(root).firstElementChild;
    preview.closed();
    preview.open(doc('one\n\ntwo\n', 1, 2));
    await vi.runAllTimersAsync();
    expect(backend.requests.at(-1)?.baseId).toBe(1);
    await backend.answer();
    expect(content(root).firstElementChild).toBe(first);
    expect(completed.map((c) => c.seq)).toEqual([1, 2]);
  });

  it('shows a notice instead of rendering above the size threshold', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setThresholdBytes(64 * 1024);
    preview.setMode('rendered');
    preview.open(doc('x'.repeat(64 * 1024 + 1)));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(0);
    expect(notice(root).hidden).toBe(false);
    expect(notice(root).textContent).toContain('Live preview is off');
    expect(notice(root).textContent).toContain('64 KB');
    expect(completed).toHaveLength(1);

    // Raising the threshold renders it.
    preview.setThresholdBytes(1024 * 1024);
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(1);
    await backend.answer();
    expect(notice(root).hidden).toBe(true);
    expect(completed).toHaveLength(2);
  });

  it('uses the default threshold for a missing or invalid value', () => {
    const { preview } = setup();
    expect(() => {
      preview.setThresholdBytes(undefined);
      preview.setThresholdBytes(-5);
    }).not.toThrow();
    expect(DEFAULT_PREVIEW_THRESHOLD_BYTES).toBe(5 * 1024 * 1024);
  });

  it('shows a notice for formats without a preview and completes', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('<p>x</p>', 1, 1, 'd1', 'html'));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(0);
    expect(notice(root).textContent).toContain('no preview for this file type');
    expect(completed).toHaveLength(1);
  });

  it('reports a failed render as a block error with an inline message', async () => {
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('x\n'));
    await vi.runAllTimersAsync();
    await backend.fail('boom');
    expect(notice(root).textContent).toContain('boom');
    expect(completed).toEqual([expect.objectContaining({ blockErrors: 1 })]);
  });

  it('reports completed again when it is shown and already current', async () => {
    const { backend, preview, completed, pending } = setup();
    preview.setMode('rendered');
    preview.open(doc('x\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    preview.setMode('raw');
    preview.setMode('split');
    expect(backend.requests).toHaveLength(1);
    expect(completed).toHaveLength(2);
    expect(pending.at(-1)).toBe(false);
  });

  it('renders the edits made in raw mode when it is shown again', async () => {
    const { backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('x\n', 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    preview.setMode('raw');
    preview.changed(doc('y\n', 2));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(1);
    preview.setMode('rendered');
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(completed.at(-1)?.version).toBe(2);
  });

  it('never navigates for a link click and scrolls to in-document anchors', async () => {
    const { root, backend, preview } = setup();
    preview.setMode('rendered');
    preview.open(doc('[out](https://example.com) [in](#target)\n\n# Target\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    const links = [...root.querySelectorAll('a')];
    for (const a of links) {
      const event = new MouseEvent('click', { bubbles: true, cancelable: true });
      a.dispatchEvent(event);
      expect(event.defaultPrevented).toBe(true);
    }

    const aux = new MouseEvent('auxclick', { bubbles: true, cancelable: true, button: 1 });
    links[0]?.dispatchEvent(aux);
    expect(aux.defaultPrevented).toBe(true);
  });

  it('sends non-fragment link clicks to the host and never for refused or fragment links (ADR 0232)', async () => {
    const opened: [string, string][] = [];
    const { root, backend, preview } = setup({ openLink: (docId, href) => opened.push([docId, href]) });
    preview.setMode('rendered');
    preview.open(doc('[web](https://example.com/a) [mail](mailto:me@example.com) [rel](other.md#x) [in](#target) [bad](javascript:alert(1))\n\n# Target\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    for (const a of root.querySelectorAll('a')) {
      const event = new MouseEvent('click', { bubbles: true, cancelable: true });
      a.dispatchEvent(event);
      expect(event.defaultPrevented).toBe(true);
    }

    expect(opened).toEqual([
      ['d1', 'https://example.com/a'],
      ['d1', 'mailto:me@example.com'],
      ['d1', 'other.md#x'],
    ]);
  });

  it('shows the remote-content bar for blocked remote images and asks the host on Load (ADR 0234)', async () => {
    const asked: string[] = [];
    let answer: (allowed: boolean) => void = () => undefined;
    const { root, backend, preview } = setup({
      requestRemote: (docId) => {
        asked.push(docId);
        return new Promise<boolean>((resolve) => (answer = resolve));
      },
    });
    preview.setMode('rendered');
    preview.open(doc('![r](https://example.com/a.png) ![s](https://example.com/b.png)\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    const bar = root.querySelector('.folio-remote-bar') as HTMLElement;
    expect(bar.hidden).toBe(false);
    expect(bar.textContent).toContain('Remote content is blocked (2 remote images).');
    expect(root.dataset['folioRemoteBlocked']).toBe('2');
    expect(root.querySelector('img[src]')).toBeNull();
    const button = bar.querySelector('button') as HTMLButtonElement;
    expect(button.textContent).toBe('Load for this document');
    button.click();
    expect(asked).toEqual(['d1']);
    expect(button.disabled).toBe(true);
    // The host answers after it sent the new policy (content.policy) to the page.
    preview.setContentPolicy('d1', { remoteAllowed: true });
    answer(true);
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(bar.hidden).toBe(true);
    expect(root.dataset['folioRemoteBlocked']).toBeUndefined();
    expect([...root.querySelectorAll('img')].map((i) => i.getAttribute('src'))).toEqual(['https://example.com/a.png', 'https://example.com/b.png']);
  });

  it('keeps the bar with a message when the host refuses or fails', async () => {
    let calls = 0;
    const { root, backend, preview } = setup({
      requestRemote: () => (++calls === 1 ? Promise.resolve(false) : Promise.reject(new Error('host gone'))),
    });
    preview.setMode('rendered');
    preview.open(doc('![r](https://example.com/a.png)\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    const bar = root.querySelector('.folio-remote-bar') as HTMLElement;
    (bar.querySelector('button') as HTMLButtonElement).click();
    await vi.runAllTimersAsync();
    expect(bar.textContent).toContain('Remote content stays blocked for this document.');
    (bar.querySelector('button') as HTMLButtonElement).click();
    await vi.runAllTimersAsync();
    expect(bar.textContent).toContain('Remote content could not be loaded: host gone');
    expect(bar.hidden).toBe(false);
  });

  it('re-renders with relative images when the document gains a folder (Save As)', async () => {
    const base = 'https://doc-0123456789abcdef.folio.invalid/';
    const { root, backend, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('![a](images/a.png)\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(root.querySelector('img')?.getAttribute('src')).toBeNull();
    expect(root.querySelector('.folio-remote-bar')?.hasAttribute('hidden')).toBe(true);
    preview.setContentPolicy('d1', { resourceBase: base, remoteAllowed: false });
    await vi.runAllTimersAsync();
    expect(backend.requests.at(-1)?.policy).toEqual({ resourceBase: base, remoteAllowed: false });
    await backend.answer();
    expect(root.querySelector('img')?.getAttribute('src')).toBe(`${base}images/a.png`);
    expect(completed).toHaveLength(2);
    // The same policy again changes nothing.
    preview.setContentPolicy('d1', { resourceBase: base, remoteAllowed: false });
    await vi.runAllTimersAsync();
    expect(backend.inFlight).toBe(0);
  });

  it('remembers the top line per document for a later page', async () => {
    const { root, backend, preview, storage } = setup();
    preview.setMode('rendered');
    preview.open(doc('a\n\nb\n'));
    await vi.runAllTimersAsync();
    await backend.answer();
    root.dispatchEvent(new Event('scroll'));
    expect([...storage.keys()]).toEqual(['folio.preview.topLine.d1']);
  });

  it('disposes the backend', () => {
    const { backend, preview } = setup();
    preview.dispose();
    expect(backend.disposed).toBe(true);
  });
});

/** Slices of MIN_SLICE_BLOCKS blocks (the clock advances 1 ms per reading), each waiting for `release()`. */
function slicedSetup(extra: Partial<Pick<PreviewOptions, 'toggleTask'>> = {}): Setup & { waiting: () => number; release: () => Promise<void>; drain: () => Promise<number>; states: string[] } {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const backend = new ManualBackend();
  const completed: RenderCompletedPayload[] = [];
  const pending: boolean[] = [];
  const storage = new Map<string, string>();
  const states: string[] = [];
  const tracker = new PageRenderTracker((state, seq) => states.push(`${state}:${String(seq)}`));
  tracker.editor('complete', 1);
  let clock = 0;
  const queue: (() => void)[] = [];
  const preview = new LivePreview({
    root,
    backend,
    emit: (p) => completed.push(p),
    setPending: (p) => {
      pending.push(p);
      tracker.preview(p);
    },
    storage: { getItem: (k) => storage.get(k) ?? null, setItem: (k, v) => storage.set(k, v) },
    schedule: (fn) => {
      fn();
    },
    slicing: { budgetMs: 4, now: () => clock++, yieldToHost: () => new Promise<void>((resolve) => queue.push(resolve)) },
    ...extra,
  });
  const release = async (): Promise<void> => {
    const next = queue.shift();
    if (next === undefined) throw new Error('nothing is waiting');
    next();
    for (let i = 0; i < 6; i++) await Promise.resolve();
  };
  const drain = async (): Promise<number> => {
    let slices = 0;
    while (queue.length > 0) {
      await release();
      slices++;
    }

    return slices;
  };
  return { root, backend, preview, completed, pending, storage, waiting: () => queue.length, release, drain, states };
}

describe('LivePreview: time-sliced patches (folio-8gx.8, ADR 0807)', () => {
  const long = (word: string, n = 120): string => Array.from({ length: n }, (_, i) => (i % 15 === 0 ? `# ${word} heading ${String(i)}\n` : `${word} paragraph ${String(i)}.\n`)).join('\n');

  /** The DOM an unsliced preview shows for `text`. */
  async function unsliced(text: string): Promise<string> {
    const { root, backend, preview } = setup();
    preview.setMode('rendered');
    preview.open(doc(text));
    await vi.runAllTimersAsync();
    await backend.answer();
    const html = content(root).innerHTML;
    preview.dispose();
    return html;
  }

  it('shows the top first, stays pending until the last slice, then completes once with the unsliced DOM', async () => {
    const text = long('Alpha');
    const expected = await unsliced(text);
    const { root, backend, preview, completed, states, waiting, drain } = slicedSetup();
    preview.setMode('rendered');
    preview.open(doc(text, 3));
    await vi.runAllTimersAsync();
    await backend.answer();
    expect(waiting()).toBe(1); // sliced
    expect(content(root).childNodes.length).toBeGreaterThan(0); // the top shows already
    expect(content(root).querySelector('h1')?.textContent).toBe('Alpha heading 0');
    expect(content(root).innerHTML).not.toBe(expected);
    expect(completed).toEqual([]);
    expect(states.at(-1)).toBe('pending:1');
    expect(root.dataset['folioPreviewVersion']).toBeUndefined();

    expect(await drain()).toBeGreaterThan(2);
    expect(content(root).innerHTML).toBe(expected);
    expect(completed).toEqual([expect.objectContaining({ docId: 'd1', version: 3, blockErrors: 0 })]);
    // The editor's own completion, then pending for the whole sliced render, then complete once after the last slice.
    expect(states).toEqual(['complete:1', 'pending:1', 'complete:1']);
    expect(preview.lastRender?.stats.created).toBeGreaterThan(100);
  });

  it('a newer version mid-slicing: no interleaving, one render after it from that base, only the newest completes', async () => {
    const v1 = long('Alpha');
    const v2 = v1.replace('Alpha paragraph 1.', 'Edited paragraph 1.');
    const expected = await unsliced(v2);
    const { root, backend, preview, completed, release, drain } = slicedSetup();
    preview.setMode('split');
    preview.open(doc(v1, 1));
    await vi.runAllTimersAsync();
    await backend.answer();
    await release();
    preview.changed(doc(v2, 2));
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(1); // the sliced render is still in flight: the edit waits for it
    await drain();
    expect(completed).toEqual([]); // version 1 is shown but superseded: never completed
    await vi.runAllTimersAsync();
    expect(backend.requests).toHaveLength(2);
    expect(backend.requests[1]?.baseId).toBe(backend.requests[0]?.id);
    await backend.answer();
    await drain();
    expect(content(root).innerHTML).toBe(expected);
    expect(completed.map((c) => c.version)).toEqual([2]);
    expect(preview.lastRender?.stats.created).toBeLessThan(5); // incremental against the sliced render
  });

  it('another document opened mid-slicing cancels the sliced render: none of its blocks are added afterwards', async () => {
    const { root, backend, preview, completed, release, drain } = slicedSetup();
    preview.setMode('rendered');
    preview.open(doc(long('Alpha'), 1, 1, 'a'));
    await vi.runAllTimersAsync();
    await backend.answer();
    await release();
    preview.open(doc(long('Beta'), 1, 2, 'b'));
    expect(content(root).childNodes).toHaveLength(0);
    await vi.runAllTimersAsync();
    expect(backend.requests.map((r) => r.baseId)).toEqual([null, null]);
    await drain(); // the cancelled render's waiting slice resumes and stops
    expect(content(root).childNodes).toHaveLength(0);
    await backend.answer();
    await drain();
    expect(content(root).textContent).not.toContain('Alpha');
    expect(content(root).innerHTML).toBe(await unsliced(long('Beta')));
    expect(completed.map((c) => c.docId)).toEqual(['b']);
  });

  it('closing the document mid-slicing stops the sliced render and completes nothing', async () => {
    const { root, backend, preview, completed, release, drain } = slicedSetup();
    preview.setMode('rendered');
    preview.open(doc(long('Alpha')));
    await vi.runAllTimersAsync();
    await backend.answer();
    await release();
    preview.closed();
    const count = content(root).childNodes.length;
    await drain();
    expect(content(root).childNodes).toHaveLength(count);
    expect(completed).toEqual([]);
  });

  it('a heading picked in the outline before its block was inserted is revealed when the render finished', async () => {
    const text = long('Alpha');
    const { root, backend, preview, drain } = slicedSetup();
    preview.setMode('rendered');
    preview.open(doc(text));
    await vi.runAllTimersAsync();
    await backend.answer();
    const lastHeading = text.split('\n').findLastIndex((l) => l.startsWith('# ')) + 1;
    expect(content(root).querySelector(`h1[data-source-start="${String(lastHeading)}"]`)).toBeNull();
    const top = vi.fn();
    Object.defineProperty(root, 'scrollTop', { configurable: true, get: () => 0, set: top });
    expect(preview.revealLine(lastHeading)).toBe(true);
    expect(top).not.toHaveBeenCalled();
    await drain();
    expect(content(root).querySelector(`h1[data-source-start="${String(lastHeading)}"]`)).not.toBeNull();
    expect(top).toHaveBeenCalledTimes(1);
  });
});

describe('LivePreview: option changes during a render (folio-8gx.13)', () => {
  const text = '# Title\n\n- [ ] one\n\nbody\n';
  const withTasks = (version: number, languageId = 'markdown'): PreviewDocument => ({ ...doc(text, version, 1, 'd1', languageId), readOnly: false });
  const refuse = { toggleTask: () => ({ toggled: false, reason: 'stale-preview' }) as const };
  const base = 'https://doc-0123456789abcdef.folio.invalid/';

  /** A shown, completed first render; then version 2 renders (its request in flight, unanswered). */
  async function renderingV2(s: Setup): Promise<void> {
    s.preview.setMode('rendered');
    s.preview.open(withTasks(1));
    await vi.runAllTimersAsync();
    await s.backend.answer();
    expect(s.completed.map((c) => c.version)).toEqual([1]);
    s.preview.changed(withTasks(2));
    await vi.runAllTimersAsync();
    expect(s.backend.inFlight).toBe(1);
  }

  it('a language change during a render shows the notice and completes only for it', async () => {
    const s = setup();
    await renderingV2(s);
    s.preview.languageChanged(withTasks(2, 'plaintext'));
    await s.backend.answer();
    expect(s.completed.map((c) => c.version)).toEqual([1]); // the Markdown render is not the current options
    await vi.runAllTimersAsync();
    expect(notice(s.root).hidden).toBe(false);
    expect(notice(s.root).textContent).toContain('no preview for this file type');
    expect(s.completed.map((c) => c.version)).toEqual([1, 2]);
    expect(s.root.querySelector('.folio-markdown h1')).toBeNull();
    expect(s.root.dataset['folioPreviewVersion']).toBe('2');
  });

  it('a threshold change during a render shows the size notice and completes only for it', async () => {
    const s = setup();
    await renderingV2(s);
    s.preview.setThresholdBytes(8);
    await s.backend.answer();
    expect(s.completed.map((c) => c.version)).toEqual([1]);
    await vi.runAllTimersAsync();
    expect(notice(s.root).textContent).toContain('Live preview is off');
    expect(s.completed.map((c) => c.version)).toEqual([1, 2]);
    expect(s.backend.requests).toHaveLength(2); // no third render: the notice replaced it
  });

  it('a threshold raised during a render of a notice renders it', async () => {
    const s = setup();
    s.preview.setThresholdBytes(8);
    s.preview.setMode('rendered');
    s.preview.open(withTasks(1));
    await vi.runAllTimersAsync();
    expect(notice(s.root).textContent).toContain('Live preview is off');
    s.preview.setThresholdBytes(1024);
    await vi.runAllTimersAsync();
    expect(s.backend.inFlight).toBe(1);
    s.preview.setThresholdBytes(8); // back again while that render runs
    await s.backend.answer();
    await vi.runAllTimersAsync();
    expect(notice(s.root).textContent).toContain('Live preview is off');
    expect(s.completed.map((c) => c.version)).toEqual([1, 1]);
    expect(s.root.querySelector('.folio-markdown h1')).toBeNull();
  });

  it('a task toggle the editor refused during a render draws the preview again before completing', async () => {
    const s = setup(refuse);
    s.preview.setMode('rendered');
    s.preview.open(withTasks(1));
    await vi.runAllTimersAsync();
    await s.backend.answer();
    s.preview.setContentPolicy('d1', { resourceBase: base, remoteAllowed: false }); // a render of the same text
    await vi.runAllTimersAsync();
    expect(s.backend.inFlight).toBe(1);
    s.root.querySelector<HTMLInputElement>('input[data-task-marker]')?.click();
    await s.backend.answer();
    expect(s.completed).toHaveLength(1); // that render predates the refusal
    await vi.runAllTimersAsync();
    expect(s.backend.requests).toHaveLength(3);
    await s.backend.answer();
    expect(s.completed).toHaveLength(2);
  });

  describe('during a sliced render', () => {
    const long = (word: string, n = 120): string => Array.from({ length: n }, (_, i) => (i % 15 === 0 ? `# ${word} heading ${String(i)}\n` : `${word} paragraph ${String(i)}.\n`)).join('\n');
    const big = (version: number, languageId = 'markdown'): PreviewDocument => ({ ...doc(`- [ ] one\n\n${long('Alpha')}`, version, 1, 'd1', languageId), readOnly: false });

    /** A first render, sliced and not finished. */
    async function slicing(s: ReturnType<typeof slicedSetup>): Promise<void> {
      s.preview.setMode('rendered');
      s.preview.open(big(1));
      await vi.runAllTimersAsync();
      await s.backend.answer();
      await s.release();
      expect(s.waiting()).toBe(1);
    }

    it('a language change shows the notice, and only that render completes', async () => {
      const s = slicedSetup();
      await slicing(s);
      s.preview.languageChanged(big(1, 'plaintext'));
      await s.drain();
      expect(s.completed).toEqual([]); // the Markdown render is complete but out of date
      await vi.runAllTimersAsync();
      expect(notice(s.root).textContent).toContain('no preview for this file type');
      expect(s.completed).toHaveLength(1);
      expect(s.states.at(-1)).toBe('complete:1');
      expect(s.root.querySelector('.folio-markdown h1')).toBeNull();
    });

    it('a threshold change shows the size notice, and only that render completes', async () => {
      const s = slicedSetup();
      await slicing(s);
      s.preview.setThresholdBytes(64);
      await s.drain();
      expect(s.completed).toEqual([]);
      await vi.runAllTimersAsync();
      expect(notice(s.root).textContent).toContain('Live preview is off');
      expect(s.completed).toHaveLength(1);
      expect(s.root.querySelector('.folio-markdown h1')).toBeNull();
    });

    it('a refused toggle during a sliced render of shown content draws the preview again before completing', async () => {
      const s = slicedSetup(refuse);
      // Every paragraph holds an image, whose source depends on the content policy: a new policy rebuilds all blocks.
      const pictured: PreviewDocument = { ...big(1), getText: () => `- [ ] one\n\n${long('Alpha').replace(/paragraph (\d+)\./g, 'paragraph $1 ![a](images/a.png)')}` };
      s.preview.setMode('rendered');
      s.preview.open(pictured);
      await vi.runAllTimersAsync();
      await s.backend.answer();
      await s.drain();
      expect(s.completed).toHaveLength(1);
      s.preview.setContentPolicy('d1', { resourceBase: base, remoteAllowed: false });
      await vi.runAllTimersAsync();
      await s.backend.answer();
      expect(s.waiting()).toBe(1); // a patch of shown content: sliced, the old DOM (and its enabled boxes) stays
      s.root.querySelector<HTMLInputElement>('input[data-task-marker]')?.click();
      await s.drain();
      expect(s.completed).toHaveLength(1); // the sliced render predates the refusal
      await vi.runAllTimersAsync();
      expect(s.backend.requests).toHaveLength(3);
      await s.backend.answer();
      await s.drain();
      expect(s.completed).toHaveLength(2);
    });
  });
});

describe('exceedsUtf8Bytes', () => {
  it('counts UTF-8 bytes exactly', () => {
    expect(exceedsUtf8Bytes('abc', 3)).toBe(false);
    expect(exceedsUtf8Bytes('abcd', 3)).toBe(true);
    expect(exceedsUtf8Bytes('é', 1)).toBe(true); // 2 bytes
    expect(exceedsUtf8Bytes('é', 2)).toBe(false);
    expect(exceedsUtf8Bytes('€', 2)).toBe(true); // 3 bytes
    expect(exceedsUtf8Bytes('😀', 3)).toBe(true); // 4 bytes, 2 units
    expect(exceedsUtf8Bytes('😀', 4)).toBe(false);
    expect(exceedsUtf8Bytes('x'.repeat(10), 30)).toBe(false);
  });
});

describe('PageRenderTracker', () => {
  it('is complete only when the editor finished the seq and the preview is not pending', () => {
    const states: string[] = [];
    const tracker = new PageRenderTracker((state, seq) => states.push(`${state}:${String(seq)}`));
    tracker.editor('pending', 1);
    tracker.preview(true);
    tracker.editor('complete', 1);
    tracker.preview(false);
    tracker.preview(true); // an edit in split mode: same seq, pending again
    tracker.preview(false);
    expect(states).toEqual(['pending:1', 'pending:1', 'pending:1', 'complete:1', 'pending:1', 'complete:1']);
    expect(tracker.state).toBe('complete');
    expect(tracker.seq).toBe(1);
  });
});
