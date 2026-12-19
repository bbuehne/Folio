/**
 * Copy as rich text, pictures of formulas, diagrams, charts and maps (folio-u6y.6, ADR 0621 amendment).
 *
 * The page cannot draw these blocks into a PNG itself (KaTeX in an SVG `foreignObject` taints a canvas, web fonts are lost),
 * so the host does: it captures the page as it is on screen (WebView2 `CapturePreviewAsync`) and cuts each block out. The page's
 * part is to say where each block is and to keep the capture clean:
 *
 * - **Light only (folio-5ct).** Pictures are always of the light theme: the page offers rectangles only when it shows it. With
 *   `offscreen` it also lists every other block with its render source, and the host draws those again in the light theme on
 *   its hidden capture surface (`src/capture/`, ADR 0621 second amendment).
 * - **Which blocks.** Only a block that is drawn (`data-folio-block-state="done"`, so not pending and not an error box) and
 *   wholly visible: inside the window, inside every scrolling or clipping ancestor (the preview pane, a wide chart's own
 *   scroller), and with nothing on top of it (the find bar, a menu). Any other block keeps its source on the clipboard, as
 *   before. Nothing is scrolled, resized or re-themed to capture more: the user sees no change but the selection highlight
 *   below.
 * - **Which box.** A formula's glyphs (`.katex-html` and what is inside it), not the full-width line a display formula sits
 *   on; a diagram, chart or map its drawing (`svg`, `canvas`). A small margin is kept around a formula.
 * - **Clean pixels.** While the host captures, the blocks carry {@link CAPTURE_ATTRIBUTE}, which hides their selection
 *   highlight and focus ring (clipboard.css), until `clipboard.captureDone` or a safety timeout.
 *
 * In the cleaned copy each pictured block's source element becomes `<img src="<token>" alt="<source>">` (inside a `div` for a
 * display block), sized at 100 % content zoom; the RTF writer turns that into `{\*\folioblock <token>}`. The host replaces both
 * with the picture or, when the capture fails, with the source again.
 */
import type { RichClipboardBlock } from '../bridge/protocol';
import type { CleanedBlock } from './clean';

/** A picture token: `folio-block-picture-<nonce>-<n>` (the export's nonce rule, ADR 0601). */
export const BLOCK_PICTURE_TOKEN = /^folio-block-picture-[0-9a-f]{32}-\d+$/;

/** Set on a live block while the host captures it. */
export const CAPTURE_ATTRIBUTE = 'data-folio-capturing';

/** A rectangle in CSS pixels of the viewport. */
export interface ViewportRect {
  readonly x: number;
  readonly y: number;
  readonly width: number;
  readonly height: number;
}

/** Margin kept around a formula's glyphs, CSS pixels (display, inline). */
const MATH_MARGIN_DISPLAY = 4;
const MATH_MARGIN_INLINE = 1;
/** Slack for sub-pixel layout when testing containment, CSS pixels. */
const SLACK = 0.5;

/** True when the live block shows its rendering (not pending, not an error box). */
export function isDrawn(el: Element): boolean {
  return el.getAttribute('data-folio-block-state') === 'done' && !el.classList.contains('folio-block-error') && el.querySelector('.folio-block-error') === null;
}

function union(rects: Iterable<DOMRect>): ViewportRect | null {
  let left = Infinity;
  let top = Infinity;
  let right = -Infinity;
  let bottom = -Infinity;
  for (const r of rects) {
    if (!(r.width > 0 && r.height > 0)) continue;
    left = Math.min(left, r.left);
    top = Math.min(top, r.top);
    right = Math.max(right, r.right);
    bottom = Math.max(bottom, r.bottom);
  }

  return right > left && bottom > top ? { x: left, y: top, width: right - left, height: bottom - top } : null;
}

/** The box to picture for a live block, in viewport CSS pixels; null when it draws nothing measurable. */
export function pictureBox(el: Element): ViewportRect | null {
  if (el.getAttribute('data-folio-block') === 'math') {
    const html = el.querySelector('.katex-html');
    if (html === null) return null;
    // The glyph boxes, not the (block-level, full-width) wrappers of a display formula.
    const glyphs = union([...html.querySelectorAll('*')].map((n) => n.getBoundingClientRect()));
    if (glyphs === null) return null;
    const inline = el.getAttribute('data-folio-display') !== 'block' && el.localName === 'span';
    // An inline formula broken over two lines has two boxes: its union would take in the text between them.
    if (inline && el.getClientRects().length > 1) return null;
    const m = inline ? MATH_MARGIN_INLINE : MATH_MARGIN_DISPLAY;
    return { x: glyphs.x - m, y: glyphs.y - m, width: glyphs.width + 2 * m, height: glyphs.height + 2 * m };
  }

  const drawing = el.querySelector('svg, canvas');
  return union([(drawing ?? el).getBoundingClientRect()]);
}

/** True for an `overflow` value that clips (an unset value, as some DOMs report it, does not). */
function clips(value: string): boolean {
  return value !== '' && value !== 'visible';
}

function inside(box: ViewportRect, left: number, top: number, right: number, bottom: number): boolean {
  return box.x >= left - SLACK && box.y >= top - SLACK && box.x + box.width <= right + SLACK && box.y + box.height <= bottom + SLACK;
}

/**
 * True when `box` of the live block `el` is wholly on screen: inside the window and every clipping ancestor's client area,
 * and not covered by anything but the block itself and its ancestors (sampled at the centre and near the corners).
 */
export function wholeVisible(el: Element, box: ViewportRect, win: Window): boolean {
  if (!inside(box, 0, 0, win.innerWidth, win.innerHeight)) return false;
  for (let a = el.parentElement; a !== null; a = a.parentElement) {
    const style = win.getComputedStyle(a);
    if (!clips(style.overflowX) && !clips(style.overflowY) && !clips(style.overflow)) continue;
    const r = a.getBoundingClientRect();
    // Client sizes are in the element's own (unzoomed) pixels; its box is in the viewport's.
    const zx = a instanceof HTMLElement && a.offsetWidth > 0 ? r.width / a.offsetWidth : 1;
    const zy = a instanceof HTMLElement && a.offsetHeight > 0 ? r.height / a.offsetHeight : 1;
    const left = r.left + a.clientLeft * zx;
    const top = r.top + a.clientTop * zy;
    if (!inside(box, left, top, left + a.clientWidth * zx, top + a.clientHeight * zy)) return false;
  }

  const doc = el.ownerDocument;
  if (typeof doc.elementFromPoint !== 'function') return true;
  const inset = Math.min(2, box.width / 4, box.height / 4);
  const points: [number, number][] = [
    [box.x + box.width / 2, box.y + box.height / 2],
    [box.x + inset, box.y + inset],
    [box.x + box.width - inset, box.y + inset],
    [box.x + inset, box.y + box.height - inset],
    [box.x + box.width - inset, box.y + box.height - inset],
  ];
  return points.every(([x, y]) => {
    const hit = doc.elementFromPoint(x, y);
    // The block, something in it, or the page behind it (an ancestor): nothing covers that point.
    return hit !== null && (el.contains(hit) || hit.contains(el));
  });
}

/** Where a live block is to be captured, or null when it cannot be (not drawn, detached, not wholly visible). */
export function measureBlock(el: Element, win: Window): ViewportRect | null {
  if (!el.isConnected || !isDrawn(el)) return null;
  const box = pictureBox(el);
  return box !== null && wholeVisible(el, box, win) ? box : null;
}

/** The most blocks one copy offers as pictures (`BlockPictureLimits.MaxBlocks` on the host); later ones keep their source. */
export const MAX_PICTURE_BLOCKS = 64;

/** How {@link placePictures} chooses and places the blocks. */
export interface PlacePicturesOptions {
  /** The token nonce: 32 lowercase hex digits. */
  readonly nonce: string;
  /** The view's content zoom (ADR 0734): the paste size is the block at 100 %. */
  readonly zoom: number;
  /** Where a live block is to be cut from the page, or null when it cannot be (not drawn, not visible, not the light theme). */
  readonly measure: (live: Element) => ViewportRect | null;
  /**
   * True when the host can draw blocks again on its off-screen capture surface (folio-5ct): every block becomes a placeholder,
   * with what the surface renders it from, and a rectangle only when `measure` gives one. False: only measured blocks
   * (folio-u6y.6).
   */
  readonly offscreen?: boolean;
}

/**
 * Puts a picture placeholder in the cleaned copy for each block to picture, and lists them for the host (at most
 * {@link MAX_PICTURE_BLOCKS}). A block with a rectangle is pasted at its size on screen at 100 % zoom; one without (off-screen
 * only) at the size the capture surface draws it, which the host supplies.
 */
export function placePictures(blocks: readonly CleanedBlock[], options: PlacePicturesOptions): RichClipboardBlock[] {
  const result: RichClipboardBlock[] = [];
  const scale = Number.isFinite(options.zoom) && options.zoom > 0 ? options.zoom : 1;
  const offscreen = options.offscreen === true;
  for (const block of blocks) {
    if (result.length >= MAX_PICTURE_BLOCKS) break;
    const box = block.live === undefined ? null : options.measure(block.live);
    if (box === null && !offscreen) continue;
    const doc = block.element.ownerDocument;
    const token = `folio-block-picture-${options.nonce}-${String(result.length)}`;
    const source = block.element.textContent;
    const img = doc.createElement('img');
    img.setAttribute('src', token);
    img.setAttribute('alt', source);
    const size = box === null ? null : { pasteWidth: Math.max(1, Math.round(box.width / scale)), pasteHeight: Math.max(1, Math.round(box.height / scale)) };
    if (size !== null) {
      img.setAttribute('width', String(size.pasteWidth));
      img.setAttribute('height', String(size.pasteHeight));
    }

    const display = block.source.display;
    if (display) {
      const wrapper = doc.createElement('div');
      wrapper.append(img);
      block.element.replaceWith(wrapper);
    } else {
      img.setAttribute('style', 'vertical-align:middle');
      block.element.replaceWith(img);
    }

    const entry: RichClipboardBlock = { token, kind: block.source.kind, source, display };
    if (offscreen) {
      entry.renderSource = block.source.source;
      if (block.source.language !== undefined) entry.language = block.source.language;
    }

    if (box !== null && size !== null) Object.assign(entry, { x: box.x, y: box.y, width: box.width, height: box.height }, size);
    result.push(entry);
  }

  return result;
}
