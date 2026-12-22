// @vitest-environment jsdom
// The preview when a render is stopped because it takes too long (folio-927.6, ADR 0862): what the pane says, that the page's
// render state ends, and when a later change of the text is tried. The backend's own limit: workerBackend.test.ts.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RenderCompletedPayload } from '../../../src/bridge/protocol';
import { LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';
import { RenderTimeoutError, RETRY_QUIET_MAX_MS, RETRY_QUIET_MS } from '../../../src/render/renderLimit';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';

const LIMIT = 30_000;

/** Renders every text at once, except that a text holding `slow` runs into the limit. */
class LimitedBackend implements RenderBackend {
  readonly renderer = new MarkdownRenderer();
  readonly texts: string[] = [];
  abandoned = 0;

  render(request: RenderRequest): Promise<RenderResponse> {
    this.texts.push(request.text);
    if (!request.text.includes('slow')) return Promise.resolve(this.renderer.render(request));
    return new Promise((_, reject) => {
      setTimeout(() => {
        reject(new RenderTimeoutError(LIMIT));
      }, LIMIT);
    });
  }

  abandon(): void {
    this.abandoned++;
  }

  dispose(): void {}
}

function setup(): { root: HTMLElement; backend: LimitedBackend; preview: LivePreview; completed: RenderCompletedPayload[]; pending: () => boolean } {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const backend = new LimitedBackend();
  const completed: RenderCompletedPayload[] = [];
  let pending = false;
  const preview = new LivePreview({
    root,
    backend,
    emit: (p) => completed.push(p),
    setPending: (p) => (pending = p),
    schedule: (fn) => {
      fn();
    },
  });
  preview.setMode('rendered');
  return { root, backend, preview, completed, pending: () => pending };
}

function doc(text: string, version = 1, docId = 'd1', languageId = 'markdown'): PreviewDocument {
  return { docId, seq: 1, version, languageId, readOnly: false, getText: () => text };
}

const notice = (root: HTMLElement): HTMLElement => root.querySelector('.folio-preview-notice') as HTMLElement;
const text = (root: HTMLElement): string => root.querySelector('.folio-markdown')?.textContent ?? '';
const advance = (ms: number): Promise<unknown> => vi.advanceTimersByTimeAsync(ms);

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('LivePreview: a render that was stopped', () => {
  it('says so in plain words, completes with an error and reports the problem', async () => {
    const { root, backend, preview, completed, pending } = setup();
    preview.open(doc('fine\n', 1));
    await advance(0);
    preview.changed(doc('slow\n', 2));
    await advance(0);
    expect(pending()).toBe(true);
    await advance(LIMIT);
    expect(pending()).toBe(false);
    expect(notice(root).hidden).toBe(false);
    expect(notice(root).textContent).toContain('takes too long to show');
    expect(notice(root).textContent).toContain('Nothing is lost');
    expect(text(root)).toBe('');
    expect(completed.at(-1)).toMatchObject({ version: 2, blockErrors: 1 });
    expect(preview.report('d1')).toMatchObject({ state: 'notice', version: 2, problems: [{ kind: 'render' }] });
    // The same text is not tried again.
    await advance(3_600_000);
    expect(backend.texts).toEqual(['fine\n', 'slow\n']);
  });

  it('does not tell the reader of a read-only document to edit it', async () => {
    const { root, preview } = setup();
    preview.open({ ...doc('slow\n'), readOnly: true });
    await advance(LIMIT);
    expect(notice(root).textContent).toContain('was not changed');
    expect(notice(root).textContent).not.toContain('edit');
  });

  it('renders the next change once the text was left alone for a moment, and is then as quick as before', async () => {
    const { root, backend, preview, completed, pending } = setup();
    preview.open(doc('slow\n', 1));
    await advance(LIMIT);
    preview.changed(doc('slo\n', 2));
    expect(pending()).toBe(true); // a short wait: whoever waits for the render gets the real one
    await advance(RETRY_QUIET_MS - 1);
    preview.changed(doc('sl\n', 3)); // still typing
    await advance(RETRY_QUIET_MS - 1);
    expect(backend.texts).toHaveLength(1);
    await advance(1);
    expect(backend.texts).toEqual(['slow\n', 'sl\n']);
    expect(text(root)).toBe('sl');
    expect(notice(root).hidden).toBe(true);
    expect(completed.at(-1)).toMatchObject({ version: 3, blockErrors: 0 });
    preview.changed(doc('s\n', 4));
    await advance(0);
    expect(text(root)).toBe('s');
  });

  it('a change made while the render ran is tried too', async () => {
    const { root, preview } = setup();
    preview.open(doc('slow\n', 1));
    await advance(1000);
    preview.changed(doc('mended\n', 2));
    await advance(LIMIT - 1000 + RETRY_QUIET_MS);
    expect(text(root)).toBe('mended');
  });

  it('a text that never rests is tried after a while all the same', async () => {
    const { backend, preview } = setup();
    preview.open(doc('slow\n', 1));
    await advance(LIMIT);
    for (let v = 2; v <= RETRY_QUIET_MAX_MS / 500 + 1; v++) {
      preview.changed(doc(`line ${String(v)}\n`, v));
      await advance(500);
    }

    expect(backend.texts).toHaveLength(2);
  });

  it('an agent that keeps rewriting a document that never renders costs less and less', async () => {
    const { backend, preview } = setup();
    let version = 1;
    preview.open(doc('slow\n', version));
    const minutes = 60;
    for (let i = 0; i < minutes * 60; i++) {
      await advance(1000);
      preview.changed(doc(`slow ${String(++version)}\n`, version));
    }

    // Each try takes 30 s: 120 would be a core used without a break.
    expect(backend.texts.length).toBeGreaterThan(5);
    expect(backend.texts.length).toBeLessThan(15);
  });

  /** A document stopped twice in a row, then mended: its next try is a pause away. */
  async function paused(): Promise<ReturnType<typeof setup>> {
    const s = setup();
    s.preview.open(doc('slow 1\n', 1));
    await advance(LIMIT);
    s.preview.changed(doc('slow 2\n', 2));
    await advance(RETRY_QUIET_MS + LIMIT);
    s.preview.changed(doc('mended\n', 3));
    await advance(RETRY_QUIET_MS);
    expect(s.backend.texts).toHaveLength(2);
    expect(notice(s.root).textContent).toContain('paused');
    return s;
  }

  it('a long pause keeps nobody waiting: the page completes with the reason, and shows the newest text when it ends', async () => {
    const { root, preview, completed, pending } = await paused();
    expect(pending()).toBe(false);
    expect(completed.at(-1)).toMatchObject({ version: 3, blockErrors: 1 });
    expect(preview.report('d1')).toMatchObject({ state: 'notice', version: 3, problems: [{ kind: 'render' }] });
    await advance(LIMIT);
    expect(text(root)).toBe('mended');
    expect(notice(root).hidden).toBe(true);
    expect(completed.at(-1)).toMatchObject({ version: 3, blockErrors: 0 });
  });

  it('switching to Raw and back tries at once', async () => {
    const { root, preview } = await paused();
    preview.setMode('raw');
    preview.setMode('split');
    await advance(0);
    expect(text(root)).toBe('mended');
  });

  it('another document is not held up by the pause', async () => {
    const { root, preview } = await paused();
    preview.open(doc('other\n', 1, 'd2'));
    await advance(0);
    expect(text(root)).toBe('other');
  });

  it('a language change shows its notice without waiting', async () => {
    const { root, preview } = await paused();
    preview.languageChanged(doc('mended\n', 3, 'd1', 'plaintext'));
    await advance(0);
    expect(notice(root).textContent).toContain('no preview for this file type');
  });

  it('closing the document forgets it: opened again, it is rendered at once', async () => {
    const { root, preview } = await paused();
    preview.closed();
    await advance(3_600_000);
    expect(text(root)).toBe('');
    preview.open(doc('mended\n', 1));
    await advance(0);
    expect(text(root)).toBe('mended');
  });

  it('opening another document during the render abandons it and does not wait for it', async () => {
    const { root, backend, preview, completed } = setup();
    preview.open(doc('slow\n', 1));
    await advance(100);
    preview.open(doc('other\n', 1, 'd2'));
    await advance(0);
    expect(backend.abandoned).toBe(1);
    expect(text(root)).toBe('other');
    await advance(LIMIT); // the end of the first render changes nothing
    expect(text(root)).toBe('other');
    expect(completed.map((c) => c.docId)).toEqual(['d2']);
  });
});
