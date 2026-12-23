/**
 * A picture in the preview pane (folio-d64.9, ADR 0875): an image file, or the drawing an SVG document describes.
 *
 * {@link ImageView.prepare} loads the new picture out of sight and changes nothing; {@link ImageView.commit} shows it. While the file is
 * written the last whole picture therefore stays, with a line that says so. The view never changes the document.
 */
import type { ImageShowPayload } from '../bridge/protocol';
import { stepZoom, type ZoomKey } from '../editor/keyboard';
import { type LoadedPicture, loadPicture, MAX_PIXELS, svgAddress } from './loadPicture';

/** What to show: the host's word on an image file, or the text of an SVG document. */
export type ImageSource = { readonly docId: string; readonly file: ImageShowPayload } | { readonly docId: string; readonly svg: string };

/** The tab's zoom, which Ctrl+wheel, the zoom keys and the shell's commands change (ADR 0734). */
export interface ImageZoom {
  /** The zoom relative to the one Ctrl+0 returns to. */
  relative(): number;
  by(key: ZoomKey): void;
}

/** Stands for a picture that was prepared; only {@link ImageView.commit} reads it. */
export interface PreparedImage {
  readonly docId: string;
  /** The picture to show; `keep` for the one that is there. */
  readonly picture: Shown | 'keep' | undefined;
  readonly note: string | undefined;
  /** Why no picture can be shown. */
  readonly failure: string | undefined;
}

interface Shown extends LoadedPicture {
  readonly address: string;
  readonly facts: string;
  /** False for a file that ends early: the next version replaces it even when that one is not complete either. */
  readonly whole: boolean;
}

const KEPT = 'The file is not a complete picture now, most often because it is being written. This is the last version that could be shown.';
const KEPT_SVG = 'The text is not a complete SVG drawing now. This is the last version that could be shown.';
const PARTIAL = 'The file ends early, so part of the picture may be missing.';
const NOT_AN_IMAGE = 'This file is not a picture Folio can read.';
const NOT_SVG = 'This text is not an SVG drawing that can be shown. Switch to Raw to read it.';
const NOT_SERVED = 'Folio cannot show pictures from this folder.';

export class ImageView {
  readonly element: HTMLElement;
  readonly #zoom: ImageZoom;
  readonly #note: HTMLElement;
  readonly #facts: HTMLElement;
  readonly #scale: HTMLElement;
  readonly #stage: HTMLElement;
  readonly #fitButton: HTMLButtonElement;
  readonly #actualButton: HTMLButtonElement;
  #docId: string | undefined;
  #shown: Shown | undefined;
  #fit = true;

  constructor(doc: Document, zoom?: ImageZoom) {
    this.#zoom = zoom ?? this.#ownZoom();
    const button = (label: string, name: string, run: () => void): HTMLButtonElement => {
      const el = doc.createElement('button');
      el.type = 'button';
      el.textContent = label;
      el.setAttribute('aria-label', name);
      el.title = name;
      el.addEventListener('click', run);
      return el;
    };
    const zoomButton = (label: string, name: string, key: ZoomKey): HTMLButtonElement =>
      button(label, name, () => {
        this.#zoom.by(key);
        this.layout();
      });

    this.element = doc.createElement('div');
    this.element.className = 'folio-image';
    this.element.hidden = true;
    const bar = doc.createElement('div');
    bar.className = 'folio-image-bar';
    bar.setAttribute('role', 'group');
    bar.setAttribute('aria-label', 'Picture');
    this.#fitButton = button('Fit', 'Fit to window', () => {
      this.#setFit(true);
    });
    this.#actualButton = button('Actual size', 'Actual size', () => {
      this.#setFit(false);
    });
    this.#scale = doc.createElement('span');
    this.#scale.className = 'folio-image-scale';
    this.#facts = doc.createElement('span');
    this.#facts.className = 'folio-image-facts';
    bar.append(this.#fitButton, this.#actualButton, zoomButton('−', 'Zoom out', 'out'), this.#scale, zoomButton('+', 'Zoom in', 'in'), this.#facts);
    this.#note = doc.createElement('div');
    this.#note.className = 'folio-image-note';
    this.#note.setAttribute('role', 'status');
    this.#stage = doc.createElement('div');
    this.#stage.className = 'folio-image-stage';
    this.#stage.tabIndex = 0; // the arrow keys scroll a picture that is larger than the pane
    this.#stage.setAttribute('role', 'region');
    this.#stage.setAttribute('aria-label', 'Picture area');
    this.element.append(bar, this.#note, this.#stage);
  }

  /** Loads what `source` names. Never rejects. */
  async prepare(source: ImageSource): Promise<PreparedImage> {
    const { docId } = source;
    const kept = this.#docId === docId && this.#shown?.whole === true;
    const keep = (note: string): PreparedImage => ({ docId, picture: 'keep', note, failure: undefined });
    const fail = (failure: string): PreparedImage => ({ docId, picture: undefined, note: failure, failure });
    const file = 'file' in source ? source.file : undefined;
    const broken = (): PreparedImage => (file === undefined ? (kept ? keep(KEPT_SVG) : fail(NOT_SVG)) : kept ? keep(KEPT) : fail(NOT_AN_IMAGE));

    switch (file?.problem) {
      case 'tooManyPixels':
        return fail(tooManyPixels(file.width ?? 0, file.height ?? 0));
      case 'tooLarge':
        return fail(`This file is ${formatSize(file.bytes)}, which is more than the ${formatSize(file.maxBytes)} Folio shows.`);
      case 'notServed':
        return fail(NOT_SERVED);
      case 'unreadable':
        return broken();
      case undefined:
    }

    const whole = file?.complete ?? true;
    if (!whole && kept) return keep(KEPT);
    const address = file === undefined ? svgAddress('svg' in source ? source.svg : '') : (file.url ?? '');
    if (kept && this.#shown?.address === address) return { docId, picture: 'keep', note: undefined, failure: undefined };
    const result = await loadPicture(this.element.ownerDocument, address);
    if ('failure' in result) return result.failure === 'broken' ? broken() : fail(tooManyPixels(result.width, result.height));

    const bytes = file?.bytes ?? ('svg' in source ? new TextEncoder().encode(source.svg).length : 0);
    const size = `${result.width.toLocaleString('en-US')} × ${result.height.toLocaleString('en-US')} pixels`;
    result.element.alt = `${file?.name ?? 'SVG drawing'}, ${size}`;
    result.element.className = 'folio-image-picture';
    result.element.draggable = false;
    const facts = [size, file === undefined ? 'SVG' : (file.format ?? ''), formatSize(bytes)].filter((part) => part !== '').join(' · ');
    return { docId, picture: { ...result, address, facts, whole }, note: whole ? undefined : PARTIAL, failure: undefined };
  }

  /** Shows a prepared picture. */
  commit(prepared: PreparedImage): void {
    this.element.hidden = false;
    if (this.#docId !== prepared.docId) this.#fit = true;
    this.#docId = prepared.docId;
    if (prepared.picture !== 'keep') {
      this.#shown = prepared.picture;
      this.#stage.replaceChildren(...(this.#shown === undefined ? [] : [this.#shown.element]));
      this.#facts.textContent = this.#shown?.facts ?? '';
    }

    if (this.#note.textContent !== (prepared.note ?? '')) this.#note.textContent = prepared.note ?? '';
    this.layout();
  }

  /** The pane or the zoom changed: the picture gets its size, and what was in the middle of the pane stays there. */
  layout(): void {
    for (const [button, on] of [
      [this.#fitButton, this.#fit],
      [this.#actualButton, !this.#fit],
    ] as const) {
      button.setAttribute('aria-pressed', String(on));
    }

    const shown = this.#shown;
    if (shown === undefined) {
      this.#scale.textContent = '';
      return;
    }

    const stage = this.#stage;
    const middle = {
      x: (stage.scrollLeft + stage.clientWidth / 2) / Math.max(stage.scrollWidth, 1),
      y: (stage.scrollTop + stage.clientHeight / 2) / Math.max(stage.scrollHeight, 1),
    };
    shown.element.style.width = '0'; // no scroll bars while the room is measured
    const room = { width: stage.clientWidth, height: stage.clientHeight };
    // A stage without a size (a hidden pane) keeps the picture at its own size until it has one.
    const fits = this.#fit && room.width > 0 && room.height > 0 ? Math.min(1, room.width / shown.width, room.height / shown.height) : 1;
    const scale = fits * this.#zoom.relative();
    // Whole pixels rounded down, so a picture that fits never brings a scroll bar.
    shown.element.style.width = `${String(Math.max(1, Math.floor(shown.width * scale)))}px`;
    shown.element.style.height = `${String(Math.max(1, Math.floor(shown.height * scale)))}px`;
    stage.scrollLeft = middle.x * stage.scrollWidth - stage.clientWidth / 2;
    stage.scrollTop = middle.y * stage.scrollHeight - stage.clientHeight / 2;
    const percent = scale * 100;
    this.#scale.textContent = `${percent < 1 ? percent.toFixed(1) : String(Math.round(percent))}%`;
  }

  focus(): void {
    this.#stage.focus();
  }

  clear(): void {
    this.element.hidden = true;
    this.#docId = undefined;
    this.#shown = undefined;
    this.#stage.replaceChildren();
    this.#facts.textContent = '';
    this.#note.textContent = '';
  }

  #setFit(fit: boolean): void {
    this.#fit = fit;
    this.#zoom.by('reset');
    this.layout();
  }

  /** The zoom of a view that belongs to no tab (an earlier version of a document). */
  #ownZoom(): ImageZoom {
    let zoom = 1;
    return {
      relative: () => zoom,
      by: (key) => {
        zoom = stepZoom(zoom, key);
      },
    };
  }
}

function tooManyPixels(width: number, height: number): string {
  return (
    `This picture is ${width.toLocaleString('en-US')} × ${height.toLocaleString('en-US')} pixels. Folio shows pictures of up to ` +
    `${String(MAX_PIXELS / 1_000_000)} million pixels, because larger ones can use up the computer's memory.`
  );
}

function formatSize(bytes: number): string {
  if (bytes < 1024) return bytes === 1 ? '1 byte' : `${String(bytes)} bytes`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1).replace(/\.0$/, '')} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1).replace(/\.0$/, '')} MB`;
}
