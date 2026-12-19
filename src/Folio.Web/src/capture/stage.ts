/**
 * The capture surface's stage (folio-5ct, ADR 0621 second amendment): draws the blocks of a `render` with the preview's own
 * pipeline (`render`, the page's LivePreview in the light theme) and, per `show`, scrolls one block to the top left, paints
 * the marker in the step's colour, waits until that is on screen and reports the block's box. Nothing here is visible to the
 * user: the host keeps the page in a window off every monitor.
 *
 * Blocks pair with what the preview drew by document order and kind; when the counts differ (a source the Markdown parser
 * read differently) no block of that render is offered, so a wrong picture can never stand for a block.
 */
import { SOURCE_BLOCK_KINDS } from '../clipboard/extract';
import { isDrawn, pictureBox } from '../clipboard/blockPictures';
import { blocksToMarkdown } from './markdown';
import { markerColor } from './marker';
import type { CaptureBox, CaptureHostMessage, CaptureRender, CaptureRendered, CaptureShow, CaptureShown } from './protocol';

const SOURCE_SELECTOR = SOURCE_BLOCK_KINDS.map((k) => `[data-folio-block="${k}"]`).join(',');

/** Free space kept around a shown block, CSS pixels: the pane's offset from the marker. */
export const STAGE_MARGIN = 16;
/** The text column when the editor page gave none (the preview's `max-width`). */
export const DEFAULT_CONTENT_WIDTH = 980;

export interface CaptureStageOptions {
  readonly window: Window;
  /** The preview pane (`.folio-pane-preview.folio-capture-pane`) the renderer draws into. */
  readonly pane: HTMLElement;
  /** The marker square. */
  readonly marker: HTMLElement;
  /** Renders `markdown` into `pane` and resolves once it is drawn, async blocks settled. */
  readonly render: (markdown: string) => Promise<void>;
  /** Sends an answer to the host. */
  readonly post: (message: CaptureRendered | CaptureShown) => void;
  /** Waits until a change is on screen (tests pass an immediate one). */
  readonly nextPaint?: () => Promise<void>;
}

/** Resolves after two animation frames, or 100 ms when frames do not come. */
function twoFrames(win: Window): Promise<void> {
  return new Promise((resolve) => {
    const timer = setTimeout(resolve, 100);
    win.requestAnimationFrame(() => {
      win.requestAnimationFrame(() => {
        clearTimeout(timer);
        resolve();
      });
    });
  });
}

export class CaptureStage {
  readonly #options: CaptureStageOptions;
  #queue: Promise<void> = Promise.resolve();
  #seq = 0;
  #elements: (Element | null)[] = [];

  constructor(options: CaptureStageOptions) {
    this.#options = options;
  }

  /** Handles one host message, after the ones before it. */
  handle(message: CaptureHostMessage): Promise<void> {
    const run = this.#queue.then(() => (message.type === 'render' ? this.#render(message) : this.#show(message)));
    this.#queue = run.catch(() => undefined);
    return run;
  }

  get #article(): Element | null {
    return this.#options.pane.querySelector(':scope > article.folio-markdown');
  }

  async #render(message: CaptureRender): Promise<void> {
    const { pane, window: win } = this.#options;
    this.#seq = message.seq;
    this.#elements = [];
    pane.style.setProperty('--folio-capture-width', `${String(message.contentWidth ?? DEFAULT_CONTENT_WIDTH)}px`);
    win.scrollTo(0, 0);
    const { markdown, written } = blocksToMarkdown(message.blocks);
    await this.#options.render(markdown);
    const article = this.#article;
    const drawn = article === null ? [] : [...article.querySelectorAll(SOURCE_SELECTOR)];
    const expected = written.filter((w) => w).length;
    let next = 0;
    this.#elements = message.blocks.map((block, i) => {
      if (!written[i] || drawn.length !== expected) return null;
      const el = drawn[next++] ?? null;
      if (el?.getAttribute('data-folio-block') !== block.kind || !isDrawn(el)) return null;
      // A formula must come out inline or display as asked; the parser could read a source either way.
      if (block.kind === 'math' && (el.localName === 'span') === block.display) return null;
      return el;
    });

    let width = 0;
    let height = 0;
    const articleRight = article?.getBoundingClientRect().right ?? 0;
    for (const el of this.#elements) {
      const box = el === null ? null : pictureBox(el);
      if (box === null) continue;
      width = Math.max(width, box.x + box.width);
      height = Math.max(height, box.height);
    }

    this.#options.post({
      type: 'rendered',
      seq: message.seq,
      blocks: this.#elements.map((el) => el !== null),
      neededWidth: Math.ceil(Math.max(width, articleRight) + STAGE_MARGIN),
      neededHeight: Math.ceil(height + 2 * STAGE_MARGIN),
    });
  }

  async #show(message: CaptureShow): Promise<void> {
    const { window: win, marker } = this.#options;
    const el = message.seq === this.#seq ? (this.#elements[message.index] ?? null) : null;
    marker.style.background = markerColor(message.step);
    if (el !== null) {
      // Scroll the block to the top left of the viewport (the pane leaves room below the last one).
      const box = pictureBox(el);
      if (box !== null) win.scrollTo(0, Math.max(0, win.scrollY + box.y - STAGE_MARGIN));
    }

    await (this.#options.nextPaint ?? (() => twoFrames(win)))();
    const measured = el !== null && el.isConnected && isDrawn(el) ? pictureBox(el) : null;
    const box: CaptureBox | null = measured === null ? null : { x: measured.x, y: measured.y, width: measured.width, height: measured.height };
    this.#options.post({
      type: 'shown',
      seq: message.seq,
      index: message.index,
      step: message.step,
      box,
      viewportWidth: win.innerWidth,
      viewportHeight: win.innerHeight,
    });
  }
}
