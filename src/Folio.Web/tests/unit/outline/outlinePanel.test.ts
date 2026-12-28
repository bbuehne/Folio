import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import type { DocumentObserver, ObservedDocument } from '../../../src/editor/session';
import { extractOutline, type OutlineEntry, type OutlineKind, type OutlineResult } from '../../../src/outline/extract';
import { OUTLINE_STORAGE_KEY, OutlinePanel, combineObservers, matchHeadings } from '../../../src/outline/outlinePanel';

function memoryStorage(initial?: string): Pick<Storage, 'getItem' | 'setItem'> & { value: string | null } {
  const store: { value: string | null } = { value: initial ?? null };
  return {
    get value() {
      return store.value;
    },
    getItem: () => store.value,
    setItem: (_k: string, v: string) => {
      store.value = v;
    },
  };
}

interface Live {
  text: string;
  version: number;
}

function observed(live: Live, languageId = 'markdown', docId = 'd1'): ObservedDocument {
  return { docId, seq: 1, version: live.version, languageId, readOnly: false, getText: () => live.text };
}

const flush = async (): Promise<void> => {
  await vi.advanceTimersByTimeAsync(0);
  for (let i = 0; i < 20; i++) await Promise.resolve();
};

describe('outline panel', () => {
  let host: HTMLElement;
  let panel: OutlinePanel;
  let navigated: { entry: OutlineEntry; index: number; kind: OutlineKind }[];
  let storage: ReturnType<typeof memoryStorage>;
  const live: Live = { text: '# One\n\n## Two\n', version: 1 };

  const aside = (): HTMLElement => host.querySelector('#folio-outline') as HTMLElement;
  const toggle = (): HTMLButtonElement => host.querySelector('#folio-outline-toggle') as HTMLButtonElement;
  const items = (): HTMLButtonElement[] => [...host.querySelectorAll<HTMLButtonElement>('button.folio-outline-item')];
  const labels = (): string[] => items().map((b) => b.textContent);

  function make(options: { open?: boolean; extract?: (t: string, l: string) => Promise<OutlineResult> } = {}): void {
    storage = memoryStorage(options.open === true ? '1' : undefined);
    panel = new OutlinePanel({ host, storage, debounceMs: 250, navigate: (entry, index, kind) => navigated.push({ entry, index, kind }), ...(options.extract === undefined ? {} : { extract: options.extract }) });
  }

  // The parsers are dynamic imports: load them once with real timers so the fake-timer tests only wait on microtasks.
  beforeAll(async () => {
    await extractOutline('# x', 'markdown');
    await extractOutline('<h1>x</h1>', 'html');
  });

  beforeEach(() => {
    vi.useFakeTimers();
    host = document.createElement('main');
    document.body.append(host);
    navigated = [];
    live.text = '# One\n\n## Two\n';
    live.version = 1;
  });

  afterEach(() => {
    panel.dispose();
    host.remove();
    vi.useRealTimers();
  });

  it('is hidden with no document and for languages without an outline', async () => {
    make({ open: true });
    expect(toggle().hidden).toBe(true);
    expect(aside().hidden).toBe(true);
    panel.opened(observed(live, 'plaintext'));
    await flush();
    expect(toggle().hidden).toBe(true);
    expect(aside().hidden).toBe(true);
    expect(host.dataset['folioOutline']).toBeUndefined();
    panel.opened(observed(live, 'latex'));
    expect(toggle().hidden).toBe(true);
  });

  it('shows the floating toggle but keeps the panel closed until toggled, and does not parse while closed', async () => {
    const extract = vi.fn(extractOutline);
    make({ extract });
    panel.opened(observed(live));
    await flush();
    expect(toggle().hidden).toBe(false);
    expect(aside().hidden).toBe(true);
    expect(host.dataset['folioOutline']).toBe('closed');
    expect(toggle().getAttribute('aria-expanded')).toBe('false');
    expect(extract).not.toHaveBeenCalled();

    toggle().click();
    await flush();
    expect(aside().hidden).toBe(false);
    expect(host.dataset['folioOutline']).toBe('open');
    expect(toggle().hidden).toBe(true); // the floating button gives way to the panel's own close button
    expect(labels()).toEqual(['One', 'Two']);
    expect(extract).toHaveBeenCalledTimes(1);

    (host.querySelector('#folio-outline-close') as HTMLButtonElement).click();
    expect(aside().hidden).toBe(true);
    expect(toggle().hidden).toBe(false);
    expect(host.dataset['folioOutline']).toBe('closed');
  });

  it('Alt+Shift+O toggles the panel only while a document with an outline is open', async () => {
    make();
    const press = (init: KeyboardEventInit): void => {
      window.dispatchEvent(new KeyboardEvent('keydown', { code: 'KeyO', bubbles: true, cancelable: true, ...init }));
    };
    press({ altKey: true, shiftKey: true });
    expect(panel.isOpen).toBe(false);

    panel.opened(observed(live));
    await flush();
    press({ altKey: true, shiftKey: true });
    expect(panel.isOpen).toBe(true);
    press({ altKey: true, shiftKey: true, repeat: true }); // the keys held down
    press({ altKey: true, shiftKey: true, repeat: true });
    press({ altKey: true, shiftKey: true, repeat: true });
    expect(panel.isOpen).toBe(true);
    press({ altKey: true, shiftKey: true, ctrlKey: true }); // AltGr-style chords are left to the editor
    expect(panel.isOpen).toBe(true);
    press({ altKey: true });
    expect(panel.isOpen).toBe(true);
    press({ altKey: true, shiftKey: true });
    expect(panel.isOpen).toBe(false);

    panel.opened(observed(live, 'plaintext'));
    press({ altKey: true, shiftKey: true });
    expect(panel.isOpen).toBe(false);
  });

  it('takes the keyboard on its current or first heading only while shown (region cycling, ADR 0821)', async () => {
    make();
    panel.opened(observed(live));
    await flush();
    expect(panel.shown).toBe(false);
    expect(panel.focus()).toBe(false);
    panel.setOpen(true);
    await flush();
    expect(panel.shown).toBe(true);
    expect(panel.element).toBe(aside());
    expect(panel.focus()).toBe(true);
    expect(document.activeElement).toBe(items()[0]);
    items()[1]?.click();
    expect(panel.focus()).toBe(true);
    expect(document.activeElement).toBe(items()[1]);
  });

  it('remembers the open state in storage and reads it back', () => {
    make();
    panel.opened(observed(live));
    toggle().click();
    expect(storage.value).toBe('1');
    toggle().click();
    expect(storage.value).toBe('0');
    panel.dispose();

    storage = memoryStorage('1');
    panel = new OutlinePanel({ host, storage, navigate: () => undefined });
    expect(panel.isOpen).toBe(true);
    expect(OUTLINE_STORAGE_KEY).toBe('folio.outline.open');
  });

  it('lists entries with depth, line and nesting, and shows placeholders and titles', async () => {
    live.text = '# A\n\n### Skipped\n\n#\n';
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    const rows = items();
    expect(rows.map((b) => [b.dataset['depth'], b.dataset['line'], b.style.getPropertyValue('--folio-outline-level')])).toEqual([
      ['1', '1', '0'],
      ['3', '3', '1'],
      ['1', '5', '0'],
    ]);
    expect(rows[2]?.textContent).toBe('(empty heading)');
    expect(rows[1]?.title).toBe('Skipped (H3, line 3)');
    expect(aside().dataset['folioOutlineState']).toBe('ok');
  });

  it('says so when the document has no headings', async () => {
    live.text = 'plain\n';
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    expect(items()).toHaveLength(0);
    expect(host.querySelector('.folio-outline-status')?.textContent).toBe('No headings');
  });

  it('calls navigate with the entry, its position and kind on click, and marks it current', async () => {
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    items()[1]?.click();
    expect(navigated).toHaveLength(1);
    expect(navigated[0]?.kind).toBe('markdown');
    expect(navigated[0]?.index).toBe(1);
    expect(navigated[0]?.entry).toMatchObject({ depth: 2, text: 'Two', line: 3, column: 1 });
    expect(items()[1]?.getAttribute('aria-current')).toBe('location');
    items()[0]?.click();
    expect(navigated[1]?.index).toBe(0);
    expect(host.querySelectorAll('[aria-current]')).toHaveLength(1);
  });

  it('an HTML entry passes its position among the h1-h6 elements, which is what the host scrolls to (folio-y2u.7)', async () => {
    // Headings in comments, script, style, textarea and template content are not elements of the document, so they are not
    // counted: the position equals the index in the browser's document.querySelectorAll('h1,h2,h3,h4,h5,h6').
    live.text = [
      '<!doctype html><title>t</title>',
      '<!-- <h1>comment</h1> -->',
      '<h1>First</h1>',
      '<script>document.write("<h2>scripted</h2>")</script>',
      '<template><h2>inert</h2></template>',
      '<section><h3>Nested</h3></section>',
      '<textarea><h4>text</h4></textarea>',
      '<h2>Last</h2>',
    ].join('\n');
    make({ open: true });
    panel.opened(observed(live, 'html'));
    await flush();
    expect(labels()).toEqual(['First', 'Nested', 'Last']);
    items()[2]?.click();
    expect(navigated.at(-1)).toMatchObject({ index: 2, kind: 'html', entry: { text: 'Last', line: 8 } });
  });

  it('view.toggleOutline: toggles or sets the panel for the open document only', async () => {
    make();
    expect(panel.toggleFromHost('d1')).toBe(false); // no document yet
    expect(panel.isOpen).toBe(false);

    panel.opened(observed(live));
    await flush();
    expect(panel.toggleFromHost('other')).toBe(false);
    expect(panel.isOpen).toBe(false);
    expect(panel.toggleFromHost('d1')).toBe(true);
    expect(panel.isOpen).toBe(true);
    expect(aside().hidden).toBe(false);
    await flush();
    expect(labels()).toEqual(['One', 'Two']); // opening builds the list
    expect(storage.value).toBe('1');
    expect(panel.toggleFromHost('d1', true)).toBe(true); // explicit open stays open
    expect(panel.isOpen).toBe(true);
    expect(panel.toggleFromHost('d1')).toBe(true);
    expect(panel.isOpen).toBe(false);
    expect(panel.toggleFromHost('d1', false)).toBe(true);
    expect(panel.isOpen).toBe(false);

    panel.languageChanged(observed(live, 'plaintext')); // no outline for this language
    expect(panel.toggleFromHost('d1')).toBe(false);
    expect(panel.isOpen).toBe(false);
  });

  it('moves focus with the arrow keys, Home and End', async () => {
    live.text = '# A\n\n## B\n\n## C\n';
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    items()[0]?.focus();
    const press = (key: string): void => {
      document.activeElement?.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
    };
    press('ArrowDown');
    expect(document.activeElement).toBe(items()[1]);
    press('End');
    expect(document.activeElement).toBe(items()[2]);
    press('ArrowDown');
    expect(document.activeElement).toBe(items()[2]);
    press('ArrowUp');
    expect(document.activeElement).toBe(items()[1]);
    press('Home');
    expect(document.activeElement).toBe(items()[0]);
  });

  it('rebuilds after the debounce when the document changes, not before', async () => {
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    expect(labels()).toEqual(['One', 'Two']);

    live.text = '# One\n\n## Two\n\n## Three\n';
    live.version = 2;
    panel.changed(observed(live));
    await vi.advanceTimersByTimeAsync(200);
    expect(labels()).toEqual(['One', 'Two']);
    await vi.advanceTimersByTimeAsync(100);
    await flush();
    expect(labels()).toEqual(['One', 'Two', 'Three']);
    expect(aside().dataset['folioOutlineVersion']).toBe('2');
  });

  /** The document changes and the list is brought up to date. */
  async function rewrite(text: string): Promise<void> {
    live.text = text;
    live.version++;
    panel.changed(observed(live));
    await vi.advanceTimersByTimeAsync(300);
    await flush();
  }

  it('keeps the element, focus and current mark of a heading whose line moved (ADR 0861)', async () => {
    live.text = '# One\n\n## Same\n\n# Two\n\n## Same\n';
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    const before = items();
    before[3]?.click();
    before[3]?.focus();
    let blurred = 0;
    before[3]?.addEventListener('blur', () => blurred++);

    await rewrite('intro\n\n# One\n\n## New\n\n## Same\n\n# Two\n\n## Same\n');

    expect(labels()).toEqual(['One', 'New', 'Same', 'Two', 'Same']);
    expect([0, 2, 3, 4].map((i) => items()[i] === before[[0, -1, 1, 2, 3][i] ?? -1])).toEqual([true, true, true, true]);
    expect(items().map((b) => [b.dataset['index'], b.dataset['line']])).toEqual([['0', '3'], ['1', '5'], ['2', '7'], ['3', '9'], ['4', '11']]);
    expect(items()[4]?.title).toBe('Same (H2, line 11)');
    expect(items()[4]?.getAttribute('aria-current')).toBe('location');
    expect(document.activeElement).toBe(before[3]);
    expect(blurred).toBe(0); // it never lost the focus
    items()[4]?.click();
    expect(navigated.at(-1)).toMatchObject({ index: 4, entry: { text: 'Same', line: 11 } });
  });

  it('moves the focus to the heading that took the place of a removed one, and marks none current', async () => {
    live.text = '# A\n\n# B\n\n# C\n';
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    items()[1]?.click();
    items()[1]?.focus();

    await rewrite('# A\n\n# C\n');
    expect(document.activeElement).toBe(items()[1]);
    expect(document.activeElement?.textContent).toBe('C');
    expect(host.querySelectorAll('[aria-current]')).toHaveLength(0);

    await rewrite('# A\n\n# Renamed\n'); // the heading was rewritten in place
    expect(document.activeElement?.textContent).toBe('Renamed');

    await rewrite('# A\n');
    expect(document.activeElement?.textContent).toBe('A');

    await rewrite('nothing\n');
    expect(document.activeElement).toBe(host.querySelector('#folio-outline-close')); // the keyboard stays in the panel
  });

  it('keeps the focus on a heading that moved past another, and leaves a focus elsewhere alone', async () => {
    live.text = '# A\n\n# B\n\n# C\n';
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    const c = items()[2];
    c?.focus();
    await rewrite('# C\n\n# A\n\n# B\n');
    expect(labels()).toEqual(['C', 'A', 'B']);
    expect(items()[0]).toBe(c);
    expect(document.activeElement).toBe(c);

    c?.blur();
    await rewrite('# A\n');
    expect(document.activeElement).toBe(document.body);
  });

  it('starts another document with a new list', async () => {
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    const first = items()[0];
    first?.click();
    panel.opened(observed(live, 'markdown', 'd1')); // the same document again (a resync): the rows stay
    await flush();
    expect(items()[0]).toBe(first);
    panel.opened(observed(live, 'markdown', 'd2'));
    await flush();
    expect(labels()).toEqual(['One', 'Two']);
    expect(items()[0]).not.toBe(first);
    expect(host.querySelectorAll('[aria-current]')).toHaveLength(0);
  });

  it.each([
    ['shifted', [10, 15, 20], [0, 1, 2]],
    ['first gone in place', [10, 15], [1, 2]],
    ['last gone', [5, 10], [0, 1]],
    ['one appended', [5, 10, 15, 20], [0, 1, 2, undefined]],
    ['one inserted', [5, 8, 11, 16], [0, undefined, 1, 2]],
  ])('tells equal headings apart: %s', (_name, lines, expected) => {
    const same = (line: number): { depth: number; text: string; line: number } => ({ depth: 2, text: 'Example', line });
    expect(matchHeadings([5, 10, 15].map(same), lines.map(same))).toEqual(expected);
  });

  it('recognises a heading whose level changed', () => {
    expect(matchHeadings([{ depth: 1, text: 'A', line: 1 }], [{ depth: 2, text: 'A', line: 4 }])).toEqual([0]);
  });

  it('coalesces a burst of edits into one build', async () => {
    const extract = vi.fn(extractOutline);
    make({ open: true, extract });
    panel.opened(observed(live));
    await flush();
    extract.mockClear();
    for (let v = 2; v < 7; v++) {
      live.version = v;
      panel.changed(observed(live));
      await vi.advanceTimersByTimeAsync(50);
    }

    await vi.advanceTimersByTimeAsync(300);
    await flush();
    expect(extract).toHaveBeenCalledTimes(1);
  });

  it('drops the result of a build whose text has since changed', async () => {
    const resolvers: ((r: OutlineResult) => void)[] = [];
    const extract = (): Promise<OutlineResult> => new Promise((resolve) => resolvers.push(resolve));
    make({ open: true, extract });
    panel.opened(observed(live));
    await vi.advanceTimersByTimeAsync(0);
    expect(resolvers).toHaveLength(1);

    live.version = 2;
    panel.changed(observed(live));
    // The first build ends after the edit: its list is for older text.
    resolvers[0]?.({ status: 'ok', kind: 'markdown', entries: [{ depth: 1, level: 0, text: 'OLD', line: 1, column: 1 }] });
    await flush();
    expect(labels()).toEqual([]);

    await vi.advanceTimersByTimeAsync(300);
    expect(resolvers).toHaveLength(2);
    resolvers[1]?.({ status: 'ok', kind: 'markdown', entries: [{ depth: 1, level: 0, text: 'NEW', line: 1, column: 1 }] });
    await flush();
    expect(labels()).toEqual(['NEW']);
  });

  it('switches kind on a language change and clears on close', async () => {
    make({ open: true });
    panel.opened(observed(live));
    await flush();
    expect(labels()).toEqual(['One', 'Two']);

    live.text = '<h1>Page</h1>';
    panel.languageChanged(observed(live, 'html'));
    await flush();
    expect(labels()).toEqual(['Page']);
    items()[0]?.click();
    expect(navigated[0]?.kind).toBe('html');

    panel.languageChanged(observed(live, 'plaintext'));
    expect(toggle().hidden).toBe(true);
    expect(items()).toHaveLength(0);

    panel.languageChanged(observed(live, 'markdown'));
    await flush();
    panel.closed();
    expect(toggle().hidden).toBe(true);
    expect(aside().hidden).toBe(true);
    expect(items()).toHaveLength(0);
  });

  it('shows a message for a document too large and for a failed build', async () => {
    make({ open: true, extract: () => Promise.resolve({ status: 'too-large', kind: 'markdown' }) });
    panel.opened(observed(live));
    await flush();
    expect(host.querySelector('.folio-outline-status')?.textContent).toContain('very large');
    panel.dispose();

    make({ open: true, extract: () => Promise.resolve({ status: 'failed', kind: 'markdown', message: 'boom' }) });
    panel.opened(observed(live));
    await flush();
    expect(host.querySelector('.folio-outline-status')?.textContent).toContain('boom');
  });
});

describe('combineObservers', () => {
  it('forwards every call to each observer in order', () => {
    const calls: string[] = [];
    const make = (name: string): DocumentObserver => ({
      opened: () => calls.push(`${name}.opened`),
      changed: () => calls.push(`${name}.changed`),
      languageChanged: () => calls.push(`${name}.languageChanged`),
      readOnlyChanged: () => calls.push(`${name}.readOnlyChanged`),
      marksChanged: () => calls.push(`${name}.marksChanged`),
      closed: () => calls.push(`${name}.closed`),
    });
    const bare: DocumentObserver = { opened: () => calls.push('bare.opened'), changed: () => undefined, languageChanged: () => undefined, closed: () => undefined };
    const both = combineObservers(make('a'), bare, make('b'));
    const doc = observed({ text: '', version: 1 });
    both.opened(doc);
    both.readOnlyChanged?.(doc);
    both.marksChanged?.(doc, { runs: [], fresh: [], rawVisible: true, mode: 'untilNextWrite', generation: 0 });
    both.closed();
    expect(calls).toEqual(['a.opened', 'bare.opened', 'b.opened', 'a.readOnlyChanged', 'b.readOnlyChanged', 'a.marksChanged', 'b.marksChanged', 'a.closed', 'b.closed']);
  });

  it('gives the event to every observer when one throws, then throws the first error (ADR 0854)', () => {
    const calls: string[] = [];
    const bad: DocumentObserver = {
      opened: () => {
        throw new Error('outline broke');
      },
      changed: () => undefined,
      languageChanged: () => undefined,
      closed: () => undefined,
    };
    const good: DocumentObserver = { opened: () => calls.push('good.opened'), changed: () => undefined, languageChanged: () => undefined, closed: () => undefined };
    expect(() => {
      combineObservers(bad, good).opened(observed({ text: '', version: 1 }));
    }).toThrow('outline broke');
    expect(calls).toEqual(['good.opened']);
  });
});
