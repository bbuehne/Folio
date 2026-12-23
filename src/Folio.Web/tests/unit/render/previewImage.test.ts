import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { ImageShowPayload, RenderCompletedPayload } from '../../../src/bridge/protocol';
import type { PictureResult } from '../../../src/image/loadPicture';
import { LivePreview, type PreviewDocument, type RenderBackend } from '../../../src/render/preview';

/** What each address answers; an address that is not here is broken. */
const answers = new Map<string, { width: number; height: number } | 'broken' | 'tooManyPixels'>();
const loads: string[] = [];

vi.mock(import('../../../src/image/loadPicture'), async (original) => ({
  ...(await original()),
  loadPicture: (doc: Document, url: string): Promise<PictureResult> => {
    loads.push(url);
    const answer = answers.get(url) ?? 'broken';
    if (answer === 'broken') return Promise.resolve({ failure: 'broken' });
    if (answer === 'tooManyPixels') return Promise.resolve({ failure: 'tooManyPixels', width: 20_000, height: 20_000 });
    const element = doc.createElement('img');
    element.dataset['from'] = url;
    return Promise.resolve({ element, ...answer });
  },
}));

const FOLDER = 'https://doc-0123456789abcdef.folio.invalid/';
const noBackend: RenderBackend = { render: () => Promise.reject(new Error('a picture is not rendered by the worker')), dispose: () => undefined };

interface Setup {
  readonly root: HTMLElement;
  readonly preview: LivePreview;
  readonly completed: RenderCompletedPayload[];
  readonly pending: () => boolean;
  readonly zoomKeys: string[];
  open(languageId?: string, text?: string, version?: number): Promise<void>;
  show(file: Partial<ImageShowPayload>): Promise<void>;
  picture(): string | undefined;
  note(): string;
  facts(): string;
}

const settle = (): Promise<void> => new Promise((r) => setTimeout(r, 170));

function setup(): Setup {
  document.body.replaceChildren();
  const root = document.createElement('div');
  document.body.append(root);
  const completed: RenderCompletedPayload[] = [];
  const zoomKeys: string[] = [];
  let pending = false;
  const preview = new LivePreview({
    root,
    backend: noBackend,
    emit: (p) => completed.push(p),
    setPending: (p) => {
      pending = p;
    },
    slicing: false,
    zoom: { relative: () => 1, by: (key) => zoomKeys.push(key) },
    schedule: (fn) => {
      fn();
    },
  });
  preview.setMode('rendered');
  preview.setContentPolicy('d1', { remoteAllowed: false, resourceBase: FOLDER });
  const text = (selector: string): string => root.querySelector(selector)?.textContent ?? '';
  return {
    root,
    preview,
    completed,
    zoomKeys,
    pending: () => pending,
    open: async (languageId = 'image', content = '', version = 1) => {
      const doc: PreviewDocument = { docId: 'd1', seq: 1, version, languageId, getText: () => content, readOnly: languageId === 'image' };
      if (version === 1) preview.open(doc);
      else preview.changed(doc);
      await settle();
    },
    show: async (file) => {
      preview.setImage({ docId: 'd1', name: 'shot.png', url: `${FOLDER}shot.png?v=1`, format: 'PNG', bytes: 2048, maxBytes: 64 * 1024 * 1024, complete: true, ...file });
      await settle();
    },
    picture: () => root.querySelector<HTMLElement>('.folio-image-stage img')?.dataset['from'],
    note: () => text('.folio-image-note'),
    facts: () => text('.folio-image-facts'),
  };
}

beforeEach(() => {
  answers.clear();
  loads.length = 0;
  answers.set(`${FOLDER}shot.png?v=1`, { width: 640, height: 480 });
  answers.set(`${FOLDER}shot.png?v=2`, { width: 800, height: 600 });
});

describe('LivePreview with an image file', () => {
  it('waits for the host, then shows the picture with its size and is complete', async () => {
    const s = setup();
    await s.open();
    expect(s.pending()).toBe(true);
    expect(s.completed).toEqual([]);
    await s.show({});
    expect(s.pending()).toBe(false);
    expect(s.picture()).toBe(`${FOLDER}shot.png?v=1`);
    expect(s.facts()).toBe('640 × 480 pixels · PNG · 2 KB');
    expect(s.root.querySelector('img')?.alt).toBe('shot.png, 640 × 480 pixels');
    expect(s.completed).toMatchObject([{ docId: 'd1', version: 1, blockErrors: 0 }]);
    expect(s.preview.report('d1')).toMatchObject({ state: 'complete', problems: [] });
  });

  it('shows a rewritten file, and does not load one that is the same', async () => {
    const s = setup();
    await s.open();
    await s.show({});
    const first = s.root.querySelector('img');
    await s.show({});
    expect(s.root.querySelector('img')).toBe(first);
    expect(loads).toHaveLength(1);
    await s.show({ url: `${FOLDER}shot.png?v=2` });
    expect(s.picture()).toBe(`${FOLDER}shot.png?v=2`);
  });

  it('keeps the last whole picture while the file is written, and says so', async () => {
    const s = setup();
    answers.set(`${FOLDER}shot.png?v=half`, { width: 640, height: 480 }); // a browser draws the part of a file that is there
    await s.open();
    await s.show({});
    for (const half of [{ url: `${FOLDER}shot.png?v=half`, complete: false }, { url: `${FOLDER}shot.png?v=broken` }]) {
      await s.show(half);
      expect(s.picture()).toBe(`${FOLDER}shot.png?v=1`);
      expect(s.note()).toContain('last version that could be shown');
      expect(s.pending()).toBe(false);
    }

    s.preview.setImage({ docId: 'd1', name: 'shot.png', bytes: 0, maxBytes: 1, complete: false, problem: 'unreadable' }); // written from the start again
    await settle();
    expect(s.picture()).toBe(`${FOLDER}shot.png?v=1`);
    await s.show({ url: `${FOLDER}shot.png?v=2` });
    expect(s.picture()).toBe(`${FOLDER}shot.png?v=2`);
    expect(s.note()).toBe('');
  });

  it('shows what there is of a file that was never whole, and replaces it', async () => {
    const s = setup();
    await s.open();
    await s.show({ complete: false });
    expect(s.picture()).toBe(`${FOLDER}shot.png?v=1`);
    expect(s.note()).toContain('ends early');
    await s.show({ url: `${FOLDER}shot.png?v=2`, complete: false });
    expect(s.picture()).toBe(`${FOLDER}shot.png?v=2`);
  });

  it.each([
    [{ problem: 'tooManyPixels', width: 60_000, height: 60_000 } as const, '60,000 × 60,000 pixels'],
    [{ problem: 'tooLarge', bytes: 70 * 1024 * 1024 } as const, '70 MB'],
    [{ problem: 'notServed' } as const, 'from this folder'],
  ])('loads nothing for %j and says why, also after a good picture', async (file, reason) => {
    const s = setup();
    await s.open();
    await s.show({});
    loads.length = 0;
    s.preview.setImage({ docId: 'd1', name: 'shot.png', bytes: 1, maxBytes: 64 * 1024 * 1024, complete: true, ...file });
    await settle();
    expect(loads).toEqual([]);
    expect(s.picture()).toBeUndefined();
    expect(s.note()).toContain(reason);
    expect(s.preview.report('d1')).toMatchObject({ state: 'notice', problems: [{ kind: 'render' }] });
  });

  it('refuses a picture that turns out to be larger than the host said', async () => {
    const s = setup();
    answers.set(`${FOLDER}shot.png?v=9`, 'tooManyPixels');
    await s.open();
    await s.show({ url: `${FOLDER}shot.png?v=9` });
    expect(s.picture()).toBeUndefined();
    expect(s.note()).toContain('20,000 × 20,000 pixels');
  });

  it.each(['https://evil.test/x.png', 'data:image/png;base64,AAAA', 'https://doc-ffffffffffffffff.folio.invalid/shot.png'])('never loads an address outside the document’s folder: %s', async (url) => {
    const s = setup();
    await s.open();
    await s.show({ url });
    expect(loads).toEqual([]);
    expect(s.picture()).toBeUndefined();
  });

  it('says which size is shown, and both buttons go back to the normal zoom', async () => {
    const s = setup();
    await s.open();
    await s.show({});
    const button = (name: string): HTMLElement | null => s.root.querySelector<HTMLElement>(`button[aria-label="${name}"]`);
    expect(button('Fit to window')?.getAttribute('aria-pressed')).toBe('true');
    button('Actual size')?.click();
    expect(button('Fit to window')?.getAttribute('aria-pressed')).toBe('false');
    expect(button('Actual size')?.getAttribute('aria-pressed')).toBe('true');
    button('Zoom in')?.click();
    button('Zoom out')?.click();
    expect(s.zoomKeys).toEqual(['reset', 'in', 'out']);
  });
});

describe('LivePreview with an SVG document', () => {
  const svg = (inside: string): string => `<svg xmlns="http://www.w3.org/2000/svg">${inside}</svg>`;

  it('shows the text as a picture and puts none of it into the page', async () => {
    const s = setup();
    const hostile = svg('<script>x</script><image href="https://evil.test/x.png"/>');
    answers.set(`data:image/svg+xml;charset=utf-8,${encodeURIComponent(hostile)}`, { width: 30, height: 20 });
    await s.open('svg', hostile);
    expect(s.picture()).toMatch(/^data:image\/svg\+xml/);
    expect(s.root.querySelector('svg, script, image')).toBeNull();
    expect(s.facts()).toContain('30 × 20 pixels · SVG · ');
  });

  it('keeps the last drawing while the text is not one', async () => {
    const s = setup();
    const good = svg('<g/>');
    answers.set(`data:image/svg+xml;charset=utf-8,${encodeURIComponent(good)}`, { width: 30, height: 20 });
    await s.open('svg', good);
    const drawing = s.picture();
    await s.open('svg', '<svg', 2);
    expect(s.picture()).toBe(drawing);
    expect(s.note()).toContain('last version that could be shown');
    expect(s.completed.at(-1)).toMatchObject({ version: 2, blockErrors: 0 });
  });

  it('says when there was never a drawing', async () => {
    const s = setup();
    await s.open('svg', 'no drawing');
    expect(s.picture()).toBeUndefined();
    expect(s.note()).toContain('Switch to Raw');
  });

  it('becomes Markdown again when the format changes', async () => {
    const s = setup();
    await s.open('svg', 'no drawing');
    s.preview.languageChanged({ docId: 'd1', seq: 1, version: 1, languageId: 'plaintext', getText: () => 'x' });
    await settle();
    expect(s.root.querySelector<HTMLElement>('.folio-image')?.hidden).toBe(true);
    expect(s.preview.image).toBeUndefined();
  });
});
