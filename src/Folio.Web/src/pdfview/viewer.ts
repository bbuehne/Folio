/**
 * The PDF view's pages (folio-7kw.4, ADR 0203): pdf.js's PDFViewer component, double-buffered so a rebuilt PDF replaces the old
 * one without a flash to page 1. A new revision is opened in a hidden slot, scrolled to the reader's position (clamped when the
 * document got shorter), and swapped in once the page at that position has been drawn; only then is the old document released.
 *
 * Security (ADR 0203): no PDF scripting (no scripting manager, no sandbox bundle shipped), no forms or XFA (annotation mode
 * ENABLE draws links and non-form annotations only; `enableXfa` off), no annotation editor, no eval (pdf.js 6 has no eval path,
 * and the page's CSP has no 'unsafe-eval'), no network beyond the page's own origin (the host serves only this folder and the
 * PDF, and the user-content environment's Chromium connects nowhere). Links in the PDF navigate the top frame, which the host
 * cancels and hands to Folio's link policy.
 */
import type { PDFDocumentLoadingTask, PDFDocumentProxy } from 'pdfjs-dist';
import type { EventBus, PDFFindController, PDFLinkService, PDFViewer } from 'pdfjs-dist/web/pdf_viewer.mjs';
import { clampPosition, readPosition, samePosition, scrollTarget, TOP, type PageBox } from './position';
import { documentPath, MAX_ZOOM, MIN_ZOOM, type HostMessage, type PageMessage, type PdfFailure, type PdfPosition, type PdfTheme } from './protocol';

type PdfjsLib = typeof import('pdfjs-dist');
type PdfjsViewer = typeof import('pdfjs-dist/web/pdf_viewer.mjs');

/** How long a rebuilt PDF may take to draw its first visible page before it is shown anyway. */
const SWAP_TIMEOUT_MS = 3_000;

/** Quiet time after scrolling before the position is reported. */
const POSITION_DEBOUNCE_MS = 150;

/** One zoom step of Ctrl+wheel, as a factor. */
const WHEEL_ZOOM_STEP = 1.1;

interface Slot {
  readonly revision: number;
  readonly container: HTMLDivElement;
  readonly eventBus: EventBus;
  readonly linkService: PDFLinkService;
  readonly findController: PDFFindController;
  readonly viewer: PDFViewer;
  document: PDFDocumentProxy | null;
  /** The load of the document; destroying it releases the document and its worker data. */
  task: PDFDocumentLoadingTask | null;
  /** Where Folio last put the scroll (to tell a reader's own scroll from it), or null. */
  placed: { top: number; left: number } | null;
  disposed: boolean;
}

export interface PdfViewDeps {
  readonly lib: PdfjsLib;
  readonly components: PdfjsViewer;
  /** Sends a message to the host. */
  readonly post: (message: PageMessage) => void;
  /** The element the slots are created in. */
  readonly root: HTMLElement;
  /** Where pdf.js's wasm image decoders are (same origin, trailing slash). */
  readonly wasmUrl: string;
}

/** The PDF view: applies host messages, reports position, zoom wishes, double-clicks and find counts. */
export class PdfView {
  private readonly deps: PdfViewDeps;
  private active: Slot | null = null;
  private pending: Slot | null = null;
  private zoom = 1;
  private positionTimer: ReturnType<typeof setTimeout> | undefined;
  private lastReported: PdfPosition | null = null;
  private lastFind: Extract<HostMessage, { type: 'find' }> | null = null;

  constructor(deps: PdfViewDeps) {
    this.deps = deps;
    this.setRenderState('complete');
  }

  /** Applies one validated host message. */
  handle(message: HostMessage): void {
    switch (message.type) {
      case 'open':
        this.setTheme(message.theme);
        this.zoom = message.zoom;
        void this.open(message.revision, message.restore);
        break;
      case 'clear':
        this.setTheme(message.theme);
        this.clear();
        this.showNote(message.note);
        break;
      case 'zoom':
        this.setZoom(message.zoom);
        break;
      case 'theme':
        this.setTheme(message.theme);
        break;
      case 'find':
        this.find(message);
        break;
    }
  }

  /** The position of the shown document now, or null when none is shown. */
  currentPosition(): PdfPosition | null {
    const slot = this.active;
    if (slot === null || slot.document === null) return null;
    return readPosition(slot.container.scrollTop, slot.container.scrollLeft, pageBoxes(slot));
  }

  private setTheme(theme: PdfTheme): void {
    document.documentElement.dataset['folioTheme'] = theme;
  }

  /**
   * Why there is no PDF yet, drawn by the page in its theme (folio-06s.5): a status line in the middle of the empty area, hidden
   * once a document shows. Text only (textContent): the host sends fixed sentences of its own, never text from a document.
   */
  private showNote(text: string): void {
    let note = document.getElementById('folio-pdf-note');
    if (note === null) {
      note = document.createElement('p');
      note.id = 'folio-pdf-note';
      note.setAttribute('role', 'status');
      this.deps.root.append(note);
    }

    note.textContent = text;
    note.hidden = text.length === 0;
  }

  private setRenderState(state: 'loading' | 'complete'): void {
    document.documentElement.dataset['folioRenderState'] = state;
  }

  private clear(): void {
    this.release(this.pending);
    this.pending = null;
    this.release(this.active);
    this.active = null;
    this.lastReported = null;
    this.setRenderState('complete');
  }

  private createSlot(revision: number): Slot {
    const { components, root } = this.deps;
    const container = document.createElement('div');
    container.className = 'folio-pdf-slot';
    container.dataset['revision'] = String(revision);
    container.tabIndex = 0;
    container.setAttribute('role', 'document');
    container.setAttribute('aria-label', 'Compiled PDF');
    const viewerDiv = document.createElement('div');
    viewerDiv.className = 'pdfViewer';
    container.append(viewerDiv);
    container.hidden = false;
    container.classList.add('folio-pdf-slot-pending');
    root.append(container);

    const eventBus = new components.EventBus();
    const linkService = new components.PDFLinkService({
      eventBus,
      externalLinkTarget: components.LinkTarget.NONE,
      externalLinkRel: 'noopener noreferrer nofollow',
    });
    const findController = new components.PDFFindController({ eventBus, linkService });
    const viewer = new components.PDFViewer({
      container,
      viewer: viewerDiv,
      eventBus,
      linkService,
      findController,
      // Links and non-form annotations only: no forms, no annotation storage, no scripting (ADR 0203).
      annotationMode: this.deps.lib.AnnotationMode.ENABLE,
      annotationEditorMode: this.deps.lib.AnnotationEditorType.DISABLE,
      enablePermissions: false,
      removePageBorders: false,
    });
    linkService.setViewer(viewer);
    const slot: Slot = { revision, container, eventBus, linkService, findController, viewer, document: null, task: null, placed: null, disposed: false };

    eventBus.on('updatefindmatchescount', (e: { matchesCount: { current: number; total: number } }) => {
      if (slot === this.active) this.deps.post({ type: 'findResult', current: e.matchesCount.current, total: e.matchesCount.total });
    });
    eventBus.on('updatefindcontrolstate', (e: { matchesCount: { current: number; total: number } }) => {
      if (slot === this.active) this.deps.post({ type: 'findResult', current: e.matchesCount.current, total: e.matchesCount.total });
    });
    container.addEventListener('scroll', () => {
      if (slot === this.active) this.schedulePosition();
    });
    container.addEventListener('wheel', (e) => {
      this.onWheel(e);
    }, { passive: false });
    container.addEventListener('dblclick', (e) => {
      if (slot === this.active) this.onDoubleClick(slot, e);
    });
    return slot;
  }

  private release(slot: Slot | null): void {
    if (slot === null || slot.disposed) return;
    slot.disposed = true;
    try {
      slot.viewer.setDocument(null);
    } catch {
      // A viewer that never got a document has nothing to clean up.
    }
    void slot.task?.destroy();
    slot.task = null;
    slot.document = null;
    slot.container.remove();
  }

  private async open(revision: number, restore: PdfPosition | null): Promise<void> {
    this.setRenderState('loading');
    // A newer open replaces an older one that is still loading; the shown document stays until the newest is ready.
    this.release(this.pending);
    const slot = this.createSlot(revision);
    this.pending = slot;

    let pdf: PDFDocumentProxy;
    try {
      const task = this.deps.lib.getDocument({
        url: new URL(documentPath(revision), document.baseURI).href,
        enableXfa: false,
        wasmUrl: this.deps.wasmUrl,
        useSystemFonts: true,
        stopAtErrors: false,
      });
      slot.task = task;
      pdf = await task.promise;
    } catch (error) {
      if (this.pending === slot) {
        this.pending = null;
        this.release(slot);
        this.deps.post({ type: 'failed', revision, reason: failureReason(error) });
        this.setRenderState('complete');
      }
      return;
    }

    if (!this.isPending(slot)) {
      return; // released (and its load destroyed) while loading
    }

    slot.document = pdf;
    const target = restore === null ? TOP : clampPosition(restore, pdf.numPages);
    const shown = new Promise<void>((resolve) => {
      let done = false;
      const finish = (): void => {
        if (done) return;
        done = true;
        resolve();
      };
      slot.eventBus.on('pagesinit', () => {
        slot.viewer.currentScale = this.zoom;
        this.scrollTo(slot, target);
      });
      slot.eventBus.on('pagesloaded', () => {
        // Every page's real size is known now (pages of other sizes than the first): put the reader back exactly, unless the
        // reader has scrolled since the view put them there (then their own place wins).
        if (slot.placed === null || (slot.container.scrollTop === slot.placed.top && slot.container.scrollLeft === slot.placed.left)) {
          this.scrollTo(slot, target);
        }
      });
      slot.eventBus.on('pagerendered', (e: { pageNumber: number }) => {
        if (e.pageNumber === target.page) finish();
      });
      setTimeout(finish, SWAP_TIMEOUT_MS);
    });
    slot.viewer.setDocument(pdf);
    slot.linkService.setDocument(pdf, null);
    await shown;
    if (!this.isPending(slot)) return; // released, or replaced by a newer revision, while it drew

    // Swap: the new document takes the old one's place in one step, already at the reader's position.
    const old = this.active;
    this.pending = null;
    this.active = slot;
    slot.container.classList.remove('folio-pdf-slot-pending');
    this.showNote('');
    this.release(old);
    this.lastReported = null;
    this.deps.post({ type: 'opened', revision, pageCount: pdf.numPages });
    this.reportPosition();
    this.setRenderState('complete');
    if (this.lastFind !== null && this.lastFind.op !== 'stop' && this.lastFind.query.length > 0) {
      // Keep an open search on the new document (the host also asks again after a reload, ADR 0824).
      this.find({ ...this.lastFind, op: 'start' });
    }
  }

  /** True while `slot` is the newest revision being opened (it was neither released nor replaced). */
  private isPending(slot: Slot): boolean {
    return !slot.disposed && this.pending === slot;
  }

  private scrollTo(slot: Slot, position: PdfPosition): void {
    const target = scrollTarget(position, pageBoxes(slot));
    if (target === null) return;
    slot.container.scrollTop = target.top;
    slot.container.scrollLeft = target.left;
    slot.placed = { top: slot.container.scrollTop, left: slot.container.scrollLeft };
  }

  private setZoom(zoom: number): void {
    this.zoom = zoom;
    for (const slot of [this.active, this.pending]) {
      if (slot === null || slot.document === null) continue;
      const before = readPosition(slot.container.scrollTop, slot.container.scrollLeft, pageBoxes(slot));
      slot.viewer.currentScale = zoom;
      this.scrollTo(slot, before);
    }
  }

  private onWheel(e: WheelEvent): void {
    if (!e.ctrlKey) return;
    // Ctrl+wheel is the tab's content zoom (ADR 0734): ask the host, which sets the tab's zoom and sends it back.
    e.preventDefault();
    if (e.deltaY === 0) return;
    const next = e.deltaY < 0 ? this.zoom * WHEEL_ZOOM_STEP : this.zoom / WHEEL_ZOOM_STEP;
    this.deps.post({ type: 'zoomRequest', zoom: Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, next)) });
  }

  private onDoubleClick(slot: Slot, e: MouseEvent): void {
    // Where the reader double-clicked, in PDF coordinates: SyncTeX inverse search uses it (folio-7kw.5).
    const pageDiv = e.target instanceof Element ? e.target.closest<HTMLElement>('.page[data-page-number]') : null;
    if (pageDiv === null) return;
    const pageNumber = Number(pageDiv.dataset['pageNumber']);
    const view = slot.viewer.getPageView(pageNumber - 1) as { viewport?: { convertToPdfPoint(x: number, y: number): number[] } } | undefined;
    if (!Number.isInteger(pageNumber) || view?.viewport === undefined) return;
    const box = pageDiv.getBoundingClientRect();
    const [x, y] = view.viewport.convertToPdfPoint(e.clientX - box.left, e.clientY - box.top);
    if (x === undefined || y === undefined) return;
    this.deps.post({ type: 'pointer', revision: slot.revision, page: pageNumber, x, y });
  }

  private schedulePosition(): void {
    clearTimeout(this.positionTimer);
    this.positionTimer = setTimeout(() => {
      this.reportPosition();
    }, POSITION_DEBOUNCE_MS);
  }

  private reportPosition(): void {
    const slot = this.active;
    const position = this.currentPosition();
    if (slot === null || position === null) return;
    if (this.lastReported !== null && samePosition(this.lastReported, position)) return;
    this.lastReported = position;
    this.deps.post({ type: 'position', revision: slot.revision, ...position });
  }

  private find(message: Extract<HostMessage, { type: 'find' }>): void {
    this.lastFind = message;
    const slot = this.active;
    if (slot === null) return;
    if (message.op === 'stop' || message.query.length === 0) {
      slot.eventBus.dispatch('findbarclose', { source: null });
      this.deps.post({ type: 'findResult', current: 0, total: 0 });
      return;
    }

    slot.eventBus.dispatch('find', {
      source: null,
      type: message.op === 'start' ? '' : 'again',
      query: message.query,
      caseSensitive: message.matchCase,
      entireWord: message.wholeWord,
      highlightAll: true,
      findPrevious: message.op === 'previous',
      matchDiacritics: false,
    });
  }
}

/** The boxes of a slot's pages inside its container, in document order. */
function pageBoxes(slot: Slot): PageBox[] {
  const boxes: PageBox[] = [];
  const count = slot.viewer.pagesCount;
  for (let i = 0; i < count; i++) {
    const view = slot.viewer.getPageView(i) as { div?: HTMLElement } | undefined;
    const div = view?.div;
    if (div === undefined) break;
    boxes.push({ top: div.offsetTop, height: div.offsetHeight, left: div.offsetLeft, width: div.offsetWidth });
  }

  return boxes;
}

/** A fixed reason for a failed load: the page never forwards text from pdf.js (which can quote the PDF). */
export function failureReason(error: unknown): PdfFailure {
  const name = typeof error === 'object' && error !== null && 'name' in error ? String(error.name) : '';
  switch (name) {
    case 'InvalidPDFException':
      return 'invalid';
    case 'MissingPDFException':
    case 'ResponseException':
      return 'missing';
    case 'PasswordException':
      return 'password';
    default:
      return 'unexpected';
  }
}
