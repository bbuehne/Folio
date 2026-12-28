/**
 * Jump to PDF and double-click in the PDF view (folio-7kw.5, ADR 0848), with pdf.js replaced by a small fake: a reveal scrolls the
 * shown revision to the box and highlights it for a moment, a reveal for a revision still opening waits for it, one for another
 * revision is dropped, and a double-click reports a top-down point. Also where the keyboard is after a rebuilt PDF is swapped in (ADR 0894).
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { PageMessage } from '../../../src/pdfview/protocol';
import { PdfView, REVEAL_HIGHLIGHT_MS } from '../../../src/pdfview/viewer';

const PAGE_W = 612;
const PAGE_H = 792;
const GAP = 8;
const VIEW_H = 600;

type Handler = (payload: unknown) => void;

class FakeEventBus {
  private readonly handlers = new Map<string, Handler[]>();

  on(name: string, handler: Handler): void {
    this.handlers.set(name, [...(this.handlers.get(name) ?? []), handler]);
  }

  dispatch(name: string, payload: unknown = {}): void {
    for (const handler of this.handlers.get(name) ?? []) handler(payload);
  }
}

/** A page view: a laid-out div (happy-dom has no layout, so the box is defined) and pdf.js's viewport math at scale 1. */
function pageView(index: number): { div: HTMLDivElement; viewport: unknown } {
  const div = document.createElement('div');
  div.className = 'page';
  div.dataset['pageNumber'] = String(index + 1);
  Object.defineProperty(div, 'offsetTop', { get: () => index * (PAGE_H + GAP) });
  Object.defineProperty(div, 'offsetLeft', { get: () => 0 });
  Object.defineProperty(div, 'offsetHeight', { get: () => PAGE_H });
  Object.defineProperty(div, 'offsetWidth', { get: () => PAGE_W });
  const viewport = {
    viewBox: [0, 0, PAGE_W, PAGE_H],
    width: PAGE_W,
    height: PAGE_H,
    convertToViewportPoint: (x: number, y: number) => [x, PAGE_H - y],
    convertToPdfPoint: (x: number, y: number) => [x, PAGE_H - y],
  };
  return { div, viewport };
}

class FakeViewer {
  readonly views: { div: HTMLDivElement; viewport: unknown }[] = [];
  currentScale = 1;
  private readonly options: { container: HTMLDivElement; viewer: HTMLDivElement; eventBus: FakeEventBus };

  constructor(options: { container: HTMLDivElement; viewer: HTMLDivElement; eventBus: FakeEventBus }) {
    this.options = options;
    Object.defineProperty(options.container, 'clientHeight', { get: () => VIEW_H });
    Object.defineProperty(options.container, 'clientWidth', { get: () => 800 });
  }

  get pagesCount(): number {
    return this.views.length;
  }

  getPageView(index: number): unknown {
    return this.views[index];
  }

  setDocument(pdf: { numPages: number } | null): void {
    if (pdf === null) return;
    for (let i = 0; i < pdf.numPages; i++) {
      const view = pageView(i);
      this.views.push(view);
      this.options.viewer.append(view.div);
    }

    setTimeout(() => {
      this.options.eventBus.dispatch('pagesinit');
      this.options.eventBus.dispatch('pagesloaded');
      this.options.eventBus.dispatch('pagerendered', { pageNumber: 1 });
    }, 0);
  }
}

function makeView(): { view: PdfView; root: HTMLElement; posted: PageMessage[] } {
  const root = document.createElement('div');
  document.body.append(root);
  const posted: PageMessage[] = [];
  const components = {
    EventBus: FakeEventBus,
    PDFLinkService: class {
      readonly fake = 'link service';
      setViewer(): void {
        // the fake has no links
      }
      setDocument(): void {
        // the fake has no links
      }
    },
    PDFFindController: class {
      readonly fake = 'find controller';
    },
    PDFViewer: FakeViewer,
    LinkTarget: { NONE: 0 },
  };
  const lib = {
    AnnotationMode: { ENABLE: 1 },
    AnnotationEditorType: { DISABLE: -1 },
    getDocument: () => ({ promise: Promise.resolve({ numPages: 3 }), destroy: () => Promise.resolve() }),
  };
  const view = new PdfView({
    lib: lib as never,
    components: components as never,
    post: (message) => posted.push(message),
    root,
    wasmUrl: 'https://pdf.folio.invalid/pdfjs/wasm/',
  });
  return { view, root, posted };
}

async function openRevision(view: PdfView, posted: PageMessage[], revision: number): Promise<void> {
  view.handle({ type: 'open', revision, restore: null, zoom: 1, theme: 'light' });
  await vi.waitFor(() => {
    expect(posted).toContainEqual({ type: 'opened', revision, pageCount: 3 });
  });
}

function slot(root: HTMLElement, revision: number): HTMLDivElement {
  const found = root.querySelector<HTMLDivElement>(`.folio-pdf-slot[data-revision="${String(revision)}"]`);
  if (found === null) throw new Error(`no slot for revision ${String(revision)}`);
  return found;
}

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
  document.body.innerHTML = '';
});

describe('reveal', () => {
  it('scrolls the box a third of the way down the view and highlights it for a moment', async () => {
    const { view, root, posted } = makeView();
    await openRevision(view, posted, 1);
    vi.useFakeTimers();

    view.handle({ type: 'reveal', revision: 1, page: 2, boxes: [{ x: 72, y: 100, w: 306, h: 12 }] });

    const container = slot(root, 1);
    expect(container.scrollTop).toBe(PAGE_H + GAP + 100 - VIEW_H / 3);
    const marks = root.querySelectorAll<HTMLElement>('.page[data-page-number="2"] .folio-sync-highlight');
    expect(marks).toHaveLength(1);
    const mark = marks[0];
    if (mark === undefined) throw new Error('no highlight');
    expect(parseFloat(mark.style.left)).toBeCloseTo((72 / PAGE_W) * 100, 6);
    expect(parseFloat(mark.style.top)).toBeCloseTo((100 / PAGE_H) * 100, 6);
    expect(parseFloat(mark.style.width)).toBeCloseTo(50, 6);
    expect(mark.getAttribute('aria-hidden')).toBe('true');

    vi.advanceTimersByTime(REVEAL_HIGHLIGHT_MS);
    expect(root.querySelectorAll('.folio-sync-highlight')).toHaveLength(0);
  });

  it('a newer reveal replaces the highlight of the one before', async () => {
    const { view, root, posted } = makeView();
    await openRevision(view, posted, 1);

    view.handle({ type: 'reveal', revision: 1, page: 1, boxes: [{ x: 1, y: 1, w: 1, h: 1 }] });
    view.handle({ type: 'reveal', revision: 1, page: 3, boxes: [{ x: 1, y: 1, w: 1, h: 1 }, { x: 1, y: 20, w: 1, h: 1 }] });

    expect(root.querySelectorAll('.folio-sync-highlight')).toHaveLength(2);
    expect(root.querySelectorAll('.page[data-page-number="3"] .folio-sync-highlight')).toHaveLength(2);
  });

  it('is dropped for a revision that is neither shown nor opening, or a page the document does not have', async () => {
    const { view, root, posted } = makeView();
    await openRevision(view, posted, 1);

    view.handle({ type: 'reveal', revision: 7, page: 1, boxes: [{ x: 1, y: 1, w: 1, h: 1 }] });
    view.handle({ type: 'reveal', revision: 1, page: 4, boxes: [{ x: 1, y: 1, w: 1, h: 1 }] });

    expect(root.querySelectorAll('.folio-sync-highlight')).toHaveLength(0);
    expect(slot(root, 1).scrollTop).toBe(0);
  });

  it('waits for a revision still opening and is applied once it shows', async () => {
    const { view, root, posted } = makeView();
    await openRevision(view, posted, 1);

    view.handle({ type: 'open', revision: 2, restore: null, zoom: 1, theme: 'light' });
    view.handle({ type: 'reveal', revision: 2, page: 2, boxes: [{ x: 72, y: 400, w: 10, h: 10 }] });
    expect(root.querySelectorAll('.folio-sync-highlight')).toHaveLength(0);
    await vi.waitFor(() => {
      expect(posted).toContainEqual({ type: 'opened', revision: 2, pageCount: 3 });
    });

    expect(root.querySelectorAll('.page[data-page-number="2"] .folio-sync-highlight')).toHaveLength(1);
    expect(slot(root, 2).scrollTop).toBe(PAGE_H + GAP + 400 - VIEW_H / 3);
  });
});

describe('the keyboard when a rebuilt PDF is swapped in', () => {
  /** Opens revision 1, puts the focus on it, and swaps in revision 2 while the page has the keyboard or not. */
  async function swap(pageHasKeyboard: boolean): Promise<{ root: HTMLElement; focused: () => boolean }> {
    const { view, root, posted } = makeView();
    await openRevision(view, posted, 1);
    slot(root, 1).focus();
    expect(document.activeElement).toBe(slot(root, 1));
    vi.spyOn(document, 'hasFocus').mockReturnValue(pageHasKeyboard);
    const focus = vi.spyOn(HTMLElement.prototype, 'focus');
    await openRevision(view, posted, 2);
    return { root, focused: () => focus.mock.calls.length > 0 };
  }

  it('stays in the PDF when it was there', async () => {
    const { root } = await swap(true);
    expect(document.activeElement).toBe(slot(root, 2));
  });

  it('is not moved into the page when the editor, the folder tree or the find box has it', async () => {
    const { focused } = await swap(false);
    expect(focused()).toBe(false);
    expect(document.activeElement).toBe(document.body);
  });

  it('is on the new PDF when the page gets it back', async () => {
    const { root } = await swap(false);
    window.dispatchEvent(new Event('focus'));
    expect(document.activeElement).toBe(slot(root, 2));
  });

  it('is on the new PDF when a key arrives without a focus event', async () => {
    const { root } = await swap(false);
    document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'PageDown', bubbles: true }));
    expect(document.activeElement).toBe(slot(root, 2));
  });

  it('is on the first PDF when the page had it before there was one', async () => {
    const { view, root, posted } = makeView();
    vi.spyOn(document, 'hasFocus').mockReturnValue(true);
    await openRevision(view, posted, 1);
    expect(document.activeElement).toBe(slot(root, 1));
  });

  it('is not moved to the first PDF while the text has it', async () => {
    const { view, posted } = makeView();
    vi.spyOn(document, 'hasFocus').mockReturnValue(false);
    const focus = vi.spyOn(HTMLElement.prototype, 'focus');
    await openRevision(view, posted, 1);
    expect(focus).not.toHaveBeenCalled();
  });

  it('is not taken when the PDF did not have the focus', async () => {
    const { view, posted } = makeView();
    vi.spyOn(document, 'hasFocus').mockReturnValue(false);
    await openRevision(view, posted, 1);
    vi.spyOn(document, 'hasFocus').mockReturnValue(true);
    const focus = vi.spyOn(HTMLElement.prototype, 'focus');
    await openRevision(view, posted, 2);
    expect(focus).not.toHaveBeenCalled();
  });
});

describe('double-click', () => {
  it('reports the point in PDF points from the page top-left corner', async () => {
    const { view, root, posted } = makeView();
    await openRevision(view, posted, 1);
    const page = root.querySelector<HTMLElement>('.page[data-page-number="2"]');
    if (page === null) throw new Error('no page 2');
    page.getBoundingClientRect = () => ({ left: 10, top: 20, right: 622, bottom: 812, width: 612, height: 792, x: 10, y: 20, toJSON: () => ({}) });

    page.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, clientX: 82, clientY: 120 }));

    expect(posted).toContainEqual({ type: 'pointer', revision: 1, page: 2, x: 72, y: 100 });
  });
});
