import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { RenderCompletedPayload } from '../../../src/bridge/protocol';
import { OPEN_CHARS, ROW_CHARS } from '../../../src/log/logView';
import { LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';

/** The log view needs no worker: a render request would be a mistake. */
const noBackend: RenderBackend = {
  render: () => Promise.reject(new Error('a log is not rendered by the worker')),
  dispose: () => undefined,
};

interface Setup {
  readonly root: HTMLElement;
  readonly preview: LivePreview;
  readonly completed: RenderCompletedPayload[];
  readonly said: string[];
  /** Opens or changes the document and waits until it is shown. */
  show(text: string, version: number, options?: Partial<PreviewDocument>): Promise<void>;
  type(selector: string, value: string): Promise<void>;
  rows(): string[];
  summary(): string;
}

function setup(slicing: false | { budgetMs: number; now: () => number; yieldToHost: () => Promise<void> } = false): Setup {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const completed: RenderCompletedPayload[] = [];
  const said: string[] = [];
  const preview = new LivePreview({
    root,
    backend: noBackend,
    emit: (p) => completed.push(p),
    setPending: () => undefined,
    announce: (text) => said.push(text),
    slicing,
    schedule: (fn) => {
      fn();
    },
  });
  preview.setMode('rendered');
  const settle = async (): Promise<void> => {
    await vi.advanceTimersByTimeAsync(200);
  };
  return {
    root,
    preview,
    completed,
    said,
    show: async (text, version, options = {}) => {
      const doc: PreviewDocument = { docId: 'd1', seq: 1, version, languageId: 'log', getText: () => text, ...options };
      if (version === 1) preview.open(doc);
      else preview.changed(doc);
      await settle();
    },
    type: async (selector, value) => {
      const box = root.querySelector<HTMLInputElement | HTMLSelectElement>(selector);
      if (box === null) throw new Error(selector);
      box.value = value;
      box.dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
    },
    rows: () => [...root.querySelectorAll('.folio-log-row')].map((r) => `${r.querySelector('.folio-log-number')?.textContent ?? ''} ${r.querySelector('.folio-log-text')?.textContent ?? ''}`),
    summary: () => root.querySelector('.folio-log-summary')?.textContent ?? '',
  };
}

const row = (s: Setup, line: number): HTMLElement => {
  const found = s.root.querySelector<HTMLElement>(`.folio-log-row[data-folio-line="${String(line)}"]`);
  if (found === null) throw new Error(`no row for line ${String(line)}`);
  return found;
};

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('LivePreview with a log', () => {
  it('shows a row per line and completes with the version', async () => {
    const s = setup();
    await s.show('INFO a\r\nERROR b\r\n  at c\r\n', 1);
    expect(s.rows()).toEqual(['1 INFO a', '2 ERROR b', '3   at c']);
    expect(s.summary()).toBe('3 lines');
    expect(s.completed).toMatchObject([{ docId: 'd1', version: 1, blockErrors: 0 }]);
    expect(row(s, 2).querySelector('.folio-log-level')?.textContent).toBe('Error');
    expect(row(s, 3).querySelector('.folio-log-level')?.getAttribute('aria-label')).toBe('Error, continued from above');
    const list = s.root.querySelector('[role="treegrid"]');
    expect(list?.getAttribute('aria-rowcount')).toBe('3');
    expect(row(s, 2).getAttribute('aria-rowindex')).toBe('2');
  });

  it('adds rows for added text and leaves the others, the focus and the opened row alone', async () => {
    const s = setup();
    await s.show('{"msg":"a"}\n{"msg":"b"}\n', 1, { languageId: 'jsonl' });
    const first = row(s, 1);
    first.focus();
    first.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
    expect(first.getAttribute('aria-expanded')).toBe('true');
    const detail = first.querySelector('.folio-log-detail');
    expect(detail?.textContent).toBe('{\n  "msg": "a"\n}');
    await s.show('{"msg":"a"}\n{"msg":"b"}\n{"msg":"c"}\n', 2, { languageId: 'jsonl' });
    expect(s.rows()).toEqual(['1 a', '2 b', '3 c']);
    expect(row(s, 1)).toBe(first);
    expect(first.querySelector('.folio-log-detail')).toBe(detail);
    expect(document.activeElement).toBe(first);
  });

  it('shows a half-written last line as text and as JSON once it is whole', async () => {
    const s = setup();
    await s.show('{"level":"info","msg":"a"}\n{"level":"error","msg":"b', 1, { languageId: 'jsonl' });
    expect(s.rows()).toEqual(['1 a', '2 {"level":"error","msg":"b']);
    expect(row(s, 2).querySelector('.folio-log-level')?.textContent).toBe('Text');
    await s.show('{"level":"info","msg":"a"}\n{"level":"error","msg":"bcd"}\n', 2, { languageId: 'jsonl' });
    expect(s.rows()).toEqual(['1 a', '2 bcd']);
    expect(row(s, 2).dataset['folioLevel']).toBe('error');
  });

  it('follows a rewritten and a shortened file', async () => {
    const s = setup();
    await s.show('a\nb\nc\n', 1);
    await s.show('a\nX\n', 2);
    expect(s.rows()).toEqual(['1 a', '2 X']);
    await s.show('', 3);
    expect(s.rows()).toEqual([]);
    expect(s.root.querySelector('.folio-log-empty')?.textContent).toBe('The file has no lines.');
    await s.show('new\n', 4);
    expect(s.rows()).toEqual(['1 new']);
  });

  it('keeps an opened row only while its line is the same', async () => {
    const s = setup();
    await s.show('{"a":1}\n{"b":1}\n', 1, { languageId: 'jsonl' });
    for (const line of [1, 2]) row(s, line).querySelector('.folio-log-toggle')?.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    await s.show('{"a":1}\n{"c":1}\n', 2, { languageId: 'jsonl' });
    expect(row(s, 1).getAttribute('aria-expanded')).toBe('true');
    expect(row(s, 2).getAttribute('aria-expanded')).toBe('false');
  });

  it('filters by text and level, says how many, and goes on filtering what is added', async () => {
    const s = setup();
    await s.show('banner disk\nERROR disk\nINFO net\n', 1);
    await s.type('.folio-log-filter', 'DISK');
    expect(s.rows()).toEqual(['1 banner disk', '2 ERROR disk']);
    expect(s.summary()).toBe('2 of 3 lines');
    expect(s.said).toEqual(['2 of 3 lines']);
    await s.type('.folio-log-levels', 'error');
    expect(s.summary()).toBe('1 of 3 lines, 1 without a level not shown');
    await s.show('banner disk\nERROR disk\nINFO net\nERROR net\nERROR disk 2\n', 2);
    expect(s.rows()).toEqual(['2 ERROR disk', '5 ERROR disk 2']);
    expect(s.summary()).toBe('2 of 5 lines, 1 without a level not shown');
    expect(s.said).toHaveLength(2); // growing is not announced
    await s.type('.folio-log-filter', 'nothing has this');
    expect(s.root.querySelector('.folio-log-empty')?.textContent).toBe('No line matches the filter.');
  });

  it('offers the field filter for JSON lines only', async () => {
    const s = setup();
    await s.show('{"user":{"id":7}}\n{"user":{"id":77}}\n', 1, { languageId: 'jsonl' });
    expect(s.root.querySelector<HTMLElement>('.folio-log-field')?.hidden).toBe(false);
    await s.type('.folio-log-field', 'user.id');
    await s.type('.folio-log-value', '7');
    expect(s.summary()).toBe('1 of 2 lines');
    const t = setup();
    await t.show('a\n', 1);
    expect(t.root.querySelector<HTMLElement>('.folio-log-field')?.hidden).toBe(true);
  });

  it('shows the newest filter when it changes while the lines are filtered', async () => {
    let clock = 0;
    const s = setup({ budgetMs: 1, now: () => clock++, yieldToHost: () => new Promise((r) => setTimeout(r, 1)) });
    const text = Array.from({ length: 2000 }, (_, i) => `line ${String(i)}`).join('\n');
    s.preview.open({ docId: 'd1', seq: 1, version: 1, languageId: 'log', getText: () => text });
    await vi.advanceTimersByTimeAsync(5000);
    const box = s.root.querySelector<HTMLInputElement>('.folio-log-filter');
    if (box === null) throw new Error('no box');
    for (const value of ['line 1', 'line 19', 'line 1999']) {
      box.value = value;
      box.dispatchEvent(new Event('input', { bubbles: true }));
      await vi.advanceTimersByTimeAsync(3);
    }

    await vi.advanceTimersByTimeAsync(5000);
    expect(s.rows()).toEqual(['2000 line 1999']);
    expect(s.said).toEqual(['1 of 2,000 lines']);
  });

  it('keeps each document its filter', async () => {
    const s = setup();
    await s.show('a\nb\n', 1);
    await s.type('.folio-log-filter', 'b');
    await s.show('a\nb\n', 1, { docId: 'd2', seq: 2 });
    expect(s.summary()).toBe('2 lines');
    await s.show('a\nb\n', 1, { seq: 3 });
    expect(s.summary()).toBe('1 of 2 lines');
  });

  it('makes only text of what the file holds', async () => {
    const s = setup();
    const hostile = '<img src=x onerror="window.pwned=1"><a href="https://evil.example">x</a>';
    await s.show(`${hostile}\n\u001b]8;;https://evil.example\u0007here\u001b]8;;\u0007\n`, 1);
    expect(s.rows()).toEqual([`1 ${hostile}`, '2 here']);
    await s.show(`${JSON.stringify({ message: hostile, level: hostile, time: hostile })}\n`, 1, { languageId: 'jsonl', seq: 2, docId: 'd2' });
    row(s, 1).querySelector('.folio-log-toggle')?.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    expect(row(s, 1).querySelector('.folio-log-detail')?.textContent).toContain('<img src=x');
    expect(s.root.querySelectorAll('.folio-log-rows :is(img, a, script)')).toHaveLength(0);
  });

  it('cuts a long line and shows the rest in steps', async () => {
    const s = setup();
    const long = 'x'.repeat(OPEN_CHARS + 5);
    await s.show(`${long}\n`, 1);
    const text = (): number => row(s, 1).querySelector('.folio-log-text')?.textContent.length ?? 0;
    expect(text()).toBe(ROW_CHARS);
    row(s, 1).querySelector('.folio-log-toggle')?.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    expect(text()).toBe(OPEN_CHARS);
    expect(row(s, 1).querySelector('.folio-log-more')?.textContent).toBe('The first 100,000 characters. Show 100,000 more');
    row(s, 1).querySelector<HTMLButtonElement>('.folio-log-more button')?.click();
    expect(text()).toBe(long.length);
    expect(row(s, 1).querySelector('.folio-log-more')).toBeNull();
  });

  it('makes few elements for many lines and copies all of them', async () => {
    const s = setup();
    const lines = Array.from({ length: 30_000 }, (_, i) => `line ${String(i + 1)}`);
    await s.show(`${lines.join('\n')}\n`, 1);
    expect(s.root.querySelectorAll('.folio-log-row').length).toBeLessThan(100);
    s.preview.log?.selectAll();
    expect(s.preview.log?.selectedText()).toBe(lines.join('\n'));
    await s.type('.folio-log-filter', 'line 2999');
    s.preview.log?.selectAll();
    expect(s.preview.log?.selectedText()?.split('\n')).toEqual(['line 2999', ...Array.from({ length: 10 }, (_, i) => `line ${String(29990 + i)}`)]);
  });

  it('shows the notice above the size limit and the rows again below it', async () => {
    const s = setup();
    s.preview.setThresholdBytes(10);
    await s.show('a\n', 1);
    await s.show('a\nlonger than ten bytes\n', 2);
    expect(s.root.querySelector('.folio-log')).toBeNull();
    expect(s.root.querySelector('.folio-preview-notice')?.textContent).toContain('larger than');
    await s.show('b\n', 3);
    expect(s.rows()).toEqual(['1 b']);
  });

  it('gives the pane back when the language changes', async () => {
    const s = setup();
    await s.show('a\n', 1);
    s.preview.languageChanged({ docId: 'd1', seq: 1, version: 1, languageId: 'plaintext', getText: () => 'a\n' });
    await vi.advanceTimersByTimeAsync(200);
    expect(s.root.querySelector('.folio-log')).toBeNull();
    expect(s.preview.log).toBeUndefined();
  });
});
