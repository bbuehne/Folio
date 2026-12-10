// @vitest-environment jsdom
// jsdom, not happy-dom: the Markdown side of this preview builds blocks through DOMPurify (ADR 0230), which
// refuses to sanitize in place under happy-dom 21 (see patch.test.ts).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RenderCompletedPayload } from '../../../src/bridge/protocol';
import { type TableBackend, TableBuilder, type TableRequest, type TableResponse } from '../../../src/csv/table';
import { LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';
import { MarkdownRenderer, type RenderRequest, type RenderResponse } from '../../../src/render/renderer';

/** The real builder behind promises the test resolves when it wants. */
class ManualTableBackend implements TableBackend {
  readonly builder = new TableBuilder();
  readonly requests: TableRequest[] = [];
  readonly #waiting: { request: TableRequest; resolve: (r: TableResponse) => void }[] = [];

  render(request: TableRequest): Promise<TableResponse> {
    this.requests.push(request);
    return new Promise((resolve) => this.#waiting.push({ request, resolve }));
  }

  async answer(): Promise<void> {
    await this.answerWith((r) => this.builder.build(r));
  }

  async answerWith(make: (r: TableRequest) => TableResponse): Promise<void> {
    const next = this.#waiting.shift();
    if (next === undefined) throw new Error('nothing in flight');
    next.resolve(make(next.request));
    await Promise.resolve();
    await Promise.resolve();
  }

  get inFlight(): number {
    return this.#waiting.length;
  }

  dispose(): void {}
}

class MarkdownBackend implements RenderBackend {
  readonly renderer = new MarkdownRenderer();
  render(request: RenderRequest): Promise<RenderResponse> {
    return Promise.resolve(this.renderer.render(request));
  }

  dispose(): void {}
}

function setup(withTable = true): { root: HTMLElement; table: ManualTableBackend; preview: LivePreview; completed: RenderCompletedPayload[]; pending: boolean[] } {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const table = new ManualTableBackend();
  const completed: RenderCompletedPayload[] = [];
  const pending: boolean[] = [];
  const preview = new LivePreview({
    root,
    backend: new MarkdownBackend(),
    ...(withTable ? { tableBackend: table } : {}),
    emit: (p) => completed.push(p),
    setPending: (p) => pending.push(p),
    schedule: (fn) => {
      fn();
    },
  });
  return { root, table, preview, completed, pending };
}

function doc(text: string, version = 1, seq = 1, languageId = 'csv', docId = 'd1'): PreviewDocument {
  return { docId, seq, version, languageId, getText: () => text };
}

const rows = (root: HTMLElement): string[][] => [...root.querySelectorAll('.folio-csv tbody tr')].map((tr) => [...tr.querySelectorAll('td')].map((td) => td.textContent));

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('LivePreview with a CSV/TSV document', () => {
  it('adds no <table> to the pane until a CSV document shows rows', async () => {
    const { root, table, preview } = setup();
    expect(root.querySelectorAll('table')).toHaveLength(0);
    preview.setMode('rendered');
    preview.open(doc('a,b\n1,2\n'));
    vi.advanceTimersByTime(1);
    await table.answer();
    expect(root.querySelectorAll('table')).toHaveLength(1);
    preview.languageChanged(doc('a,b\n1,2\n', 1, 1, 'markdown'));
    vi.advanceTimersByTime(1);
    await vi.waitFor(() => {
      expect(root.querySelectorAll('table')).toHaveLength(0);
    });
  });

  it('renders the table in Rendered mode and completes with the document version', async () => {
    const { root, table, preview, completed, pending } = setup();
    preview.setMode('rendered');
    preview.open(doc('a,b\n1,2\n'));
    vi.advanceTimersByTime(1);
    expect(pending.at(-1)).toBe(true);
    await table.answer();
    expect(rows(root)).toEqual([['1', '2']]);
    expect(root.querySelector('.folio-csv')?.hasAttribute('hidden')).toBe(false);
    expect((root.querySelector('.folio-markdown') as HTMLElement).hidden).toBe(true);
    expect(pending.at(-1)).toBe(false);
    expect(completed).toHaveLength(1);
    expect(completed[0]).toMatchObject({ docId: 'd1', seq: 1, version: 1, blockErrors: 0 });
    expect(table.requests[0]).toMatchObject({ format: 'csv', headerRow: true, sort: null });
  });

  it('uses the tab format for TSV', async () => {
    const { table, preview } = setup();
    preview.setMode('rendered');
    preview.open(doc('a\tb\n1\t2\n', 1, 1, 'tsv'));
    vi.advanceTimersByTime(1);
    await table.answer();
    expect(table.requests[0]?.format).toBe('tsv');
  });

  it('updates live: edits coalesce into one follow-up render of the newest text, completed once per version', async () => {
    const { root, table, preview, completed } = setup();
    preview.setMode('split');
    preview.open(doc('a\n1\n'));
    vi.advanceTimersByTime(1);
    preview.changed(doc('a\n1\n2\n', 2));
    preview.changed(doc('a\n1\n2\n3\n', 3));
    expect(table.inFlight).toBe(1);
    await table.answer();
    expect(completed).toHaveLength(0); // version 1 is stale
    vi.advanceTimersByTime(1);
    await table.answer();
    expect(rows(root)).toEqual([['1'], ['2'], ['3']]);
    expect(completed.map((c) => c.version)).toEqual([3]);
    expect(table.requests.map((r) => r.text.length)).toEqual([4, 8]);
  });

  it('sorts through a header click: a new render with the sort, without a new version', async () => {
    const { root, table, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('n\n3\n1\n2\n'));
    vi.advanceTimersByTime(1);
    await table.answer();
    (root.querySelector('thead button') as HTMLButtonElement).click();
    vi.advanceTimersByTime(1);
    expect(table.requests.at(-1)?.sort).toEqual({ column: 0, direction: 'asc' });
    await table.answer();
    expect(rows(root)).toEqual([['1'], ['2'], ['3']]);
    expect(completed).toHaveLength(2); // the sort re-reports render.completed for the same version
    expect(completed.at(-1)?.version).toBe(1);
  });

  it('applies a render made with old options, then renders again with the new ones', async () => {
    const { root, table, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('n\n3\n1\n2\n'));
    vi.advanceTimersByTime(1);
    await table.answer();
    preview.changed(doc('n\n3\n1\n2\n0\n', 2));
    vi.advanceTimersByTime(1);
    expect(table.inFlight).toBe(1);
    (root.querySelector('thead button') as HTMLButtonElement).click(); // sort while version 2 renders
    await table.answer(); // version 2 with the old options
    expect(completed.map((c) => c.version)).toEqual([1]); // not complete: the options changed meanwhile
    vi.advanceTimersByTime(1);
    expect(table.requests.at(-1)?.sort).not.toBeNull();
    await table.answer();
    expect(rows(root)).toEqual([['0'], ['1'], ['2'], ['3']]);
    expect(completed.map((c) => c.version)).toEqual([1, 2]);
  });

  it('keeps the shown version and reports the row count of a sorted view', async () => {
    const { root, table, preview } = setup();
    preview.setMode('rendered');
    preview.open(doc('n\n3\n1\n'));
    vi.advanceTimersByTime(1);
    await table.answer();
    (root.querySelector('thead button') as HTMLButtonElement).click();
    vi.advanceTimersByTime(1);
    await table.answer();
    expect(preview.shown?.version).toBe(1);
    expect((root.querySelector('.folio-csv') as HTMLElement).dataset['folioCsvRows']).toBe('2');
  });

  it('shows the large-file notice and no table above the threshold', () => {
    const { root, table, preview, completed } = setup();
    preview.setThresholdBytes(16);
    preview.setMode('rendered');
    preview.open(doc(`a,b\n${'1,2\n'.repeat(20)}`));
    vi.advanceTimersByTime(1);
    expect(table.requests).toHaveLength(0);
    expect(root.querySelector('.folio-preview-notice')?.textContent).toContain('Live preview is off');
    expect((root.querySelector('.folio-csv') as HTMLElement).hidden).toBe(true);
    expect(completed).toHaveLength(1);
  });

  it('switches between CSV and Markdown when the language changes', async () => {
    const { root, table, preview } = setup();
    preview.setMode('rendered');
    preview.open(doc('# T\n', 1, 1, 'csv'));
    vi.advanceTimersByTime(1);
    await table.answer();
    expect(rows(root)).toEqual([]);
    preview.languageChanged(doc('# T\n', 1, 1, 'markdown'));
    vi.advanceTimersByTime(1);
    await vi.waitFor(() => {
      expect(root.querySelector('.folio-markdown h1')?.textContent).toBe('T');
    });
    expect((root.querySelector('.folio-csv') as HTMLElement).hidden).toBe(true);
    expect((root.querySelector('.folio-markdown') as HTMLElement).hidden).toBe(false);
  });

  it('shows the "no preview" notice for CSV when no table backend is configured', () => {
    const { root, preview } = setup(false);
    preview.setMode('rendered');
    preview.open(doc('a,b\n'));
    vi.advanceTimersByTime(1);
    expect(root.querySelector('.folio-preview-notice')?.textContent).toContain('no preview for this file type');
  });

  it('reports a failed table render as an error notice and blockErrors', async () => {
    const { root, table, preview, completed } = setup();
    preview.setMode('rendered');
    preview.open(doc('a\n1\n'));
    vi.advanceTimersByTime(1);
    await table.answerWith((r) => ({ ...table.builder.build(r), error: 'boom' }));
    expect(root.querySelector('.folio-preview-notice')?.textContent).toContain('boom');
    expect((root.querySelector('.folio-csv') as HTMLElement).hidden).toBe(true);
    expect(completed).toHaveLength(1);
    expect(completed[0]?.blockErrors).toBe(1);
  });
});
