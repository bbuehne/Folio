/**
 * The message channel between the PDF view page and the host (folio-7kw.4, ADR 0203).
 *
 * The PDF view runs pdf.js on user content (the compiled PDF of the user's LaTeX document), so its page gets no Folio bridge
 * (SPEC 3.4): it lives in the user-content WebView2 environment, on its own origin, with WebView2's plain web messages as its
 * only way to the host. This module is that channel's whole vocabulary, in both directions, and the validation of what the
 * host sends. The host validates what the page sends with the same rules (Folio.ViewModels `PdfViewMessages`), so a page
 * subverted by a malicious PDF can say nothing beyond these few facts: where it is scrolled to, a zoom wish, where it was
 * double-clicked (for SyncTeX), and find counts.
 *
 * DOM-free (tested in the node project). Every message is a flat JSON object with `v` (the version, 1) and `type`; numbers are
 * finite and range-checked; strings are bounded; unknown types and unknown fields are refused.
 */

/** The channel version. A host and page that disagree refuse each other's messages. */
export const PDF_CHANNEL_VERSION = 1;

/** The most pages a position can name. Far beyond any real document; a bound for validation only. */
export const MAX_PAGE = 100_000;

/** The content zoom range (ADR 0734's zoom levels lie inside it). */
export const MIN_ZOOM = 0.25;
export const MAX_ZOOM = 5;

/** The longest note a `clear` message carries (the host cuts longer ones). */
export const MAX_NOTE_LENGTH = 300;

/** The longest find query the page accepts. */
export const MAX_QUERY_LENGTH = 1_000;

/** The largest PDF coordinate a pointer message carries (points; a PDF page is at most 14 400 pt by the spec). */
export const MAX_COORDINATE = 14_400;

/** The most boxes a `reveal` message carries (the host sends at most this many). */
export const MAX_REVEAL_BOXES = 64;

/** A box on a page in PDF points from the page's top-left corner, y going down (SyncTeX's convention, ADR 0848). */
export interface PdfBox {
  readonly x: number;
  readonly y: number;
  readonly w: number;
  readonly h: number;
}

/** The light or dark chrome around the pages. The pages themselves are drawn as authored. */
export type PdfTheme = 'light' | 'dark';

/** A reading position: the page at the top of the view and how far into it, as fractions so it survives zoom and rebuilds. */
export interface PdfPosition {
  /** 1-based page number at the top edge of the view. */
  readonly page: number;
  /** How far the top edge of the view is into that page, as a fraction of the page's height, 0 to 1. */
  readonly top: number;
  /** How far the left edge of the view is into the page width, as a fraction of it, 0 to 1 (0 when the page fits). */
  readonly left: number;
}

/** What the find bar asks for. */
export type PdfFindOp = 'start' | 'next' | 'previous' | 'stop';

/** Host to page. */
export type HostMessage =
  | {
      readonly type: 'open';
      /** The PDF to show is `document/<revision>.pdf` on the page's own origin; nothing else can be named. */
      readonly revision: number;
      /** Where to put the reader: the old position of a rebuilt document (kept, never page 1), or null for the top. */
      readonly restore: PdfPosition | null;
      readonly zoom: number;
      readonly theme: PdfTheme;
    }
  /** No PDF to show: only `note` (why there is none yet), drawn by the page in `theme` (folio-06s.5). */
  | { readonly type: 'clear'; readonly theme: PdfTheme; readonly note: string }
  | { readonly type: 'zoom'; readonly zoom: number }
  | { readonly type: 'theme'; readonly theme: PdfTheme }
  /** Show in PDF (SyncTeX forward search, folio-7kw.5): scroll `page` of `revision` to the boxes and highlight them briefly. */
  | { readonly type: 'reveal'; readonly revision: number; readonly page: number; readonly boxes: readonly PdfBox[] }
  | {
      readonly type: 'find';
      readonly op: PdfFindOp;
      readonly query: string;
      readonly matchCase: boolean;
      readonly wholeWord: boolean;
    };

/** Why a PDF could not be shown. A fixed set: the page never sends text taken from the PDF. */
export type PdfFailure = 'invalid' | 'missing' | 'password' | 'unexpected';

/** Page to host. */
export type PageMessage =
  | { readonly type: 'ready' }
  | { readonly type: 'opened'; readonly revision: number; readonly pageCount: number }
  | { readonly type: 'failed'; readonly revision: number; readonly reason: PdfFailure }
  | ({ readonly type: 'position'; readonly revision: number } & PdfPosition)
  | { readonly type: 'zoomRequest'; readonly zoom: number }
  /** A double-click (SyncTeX inverse search): PDF points from the page's top-left corner, y going down. */
  | { readonly type: 'pointer'; readonly revision: number; readonly page: number; readonly x: number; readonly y: number }
  | { readonly type: 'findResult'; readonly current: number; readonly total: number };

type Fields = Readonly<Record<string, unknown>>;

function isRecord(value: unknown): value is Fields {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/** True when `fields` has exactly the keys `v`, `type` and `allowed`. */
function exactKeys(fields: Fields, allowed: readonly string[]): boolean {
  const keys = Object.keys(fields);
  if (keys.length !== allowed.length + 2) return false;
  return keys.every((k) => k === 'v' || k === 'type' || allowed.includes(k));
}

function isInt(value: unknown, min: number, max: number): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= min && value <= max;
}

function isNumberIn(value: unknown, min: number, max: number): value is number {
  return typeof value === 'number' && Number.isFinite(value) && value >= min && value <= max;
}

function isTheme(value: unknown): value is PdfTheme {
  return value === 'light' || value === 'dark';
}

/** A position object, or undefined when it is not one. */
export function parsePosition(value: unknown): PdfPosition | undefined {
  if (!isRecord(value)) return undefined;
  const keys = Object.keys(value);
  if (keys.length !== 3 || !keys.every((k) => k === 'page' || k === 'top' || k === 'left')) return undefined;
  const { page, top, left } = value;
  if (!isInt(page, 1, MAX_PAGE) || !isNumberIn(top, 0, 1) || !isNumberIn(left, 0, 1)) return undefined;
  return { page, top, left };
}

/** A box object (exactly x, y, w, h, each within 0..MAX_COORDINATE), or undefined when it is not one. */
export function parseBox(value: unknown): PdfBox | undefined {
  if (!isRecord(value)) return undefined;
  const keys = Object.keys(value);
  if (keys.length !== 4 || !keys.every((k) => k === 'x' || k === 'y' || k === 'w' || k === 'h')) return undefined;
  const { x, y, w, h } = value;
  if (!isNumberIn(x, 0, MAX_COORDINATE) || !isNumberIn(y, 0, MAX_COORDINATE)) return undefined;
  if (!isNumberIn(w, 0, MAX_COORDINATE) || !isNumberIn(h, 0, MAX_COORDINATE)) return undefined;
  return { x, y, w, h };
}

/**
 * The host's message, or null when it is not one this page understands. Anything else (another version, an unknown type, a
 * missing or extra field, a number out of range) is refused whole; the page then ignores it.
 */
export function parseHostMessage(data: unknown): HostMessage | null {
  if (!isRecord(data) || data['v'] !== PDF_CHANNEL_VERSION || typeof data['type'] !== 'string') return null;
  switch (data['type']) {
    case 'open': {
      if (!exactKeys(data, ['revision', 'restore', 'zoom', 'theme'])) return null;
      const { revision, restore, zoom, theme } = data;
      if (!isInt(revision, 1, Number.MAX_SAFE_INTEGER) || !isNumberIn(zoom, MIN_ZOOM, MAX_ZOOM) || !isTheme(theme)) return null;
      let position: PdfPosition | null = null;
      if (restore !== null) {
        const parsed = parsePosition(restore);
        if (parsed === undefined) return null;
        position = parsed;
      }
      return { type: 'open', revision, restore: position, zoom, theme };
    }
    case 'clear':
    {
      if (!exactKeys(data, ['theme', 'note'])) return null;
      const { theme, note } = data;
      if (!isTheme(theme) || typeof note !== 'string' || note.length > MAX_NOTE_LENGTH) return null;
      return { type: 'clear', theme, note };
    }
    case 'zoom': {
      if (!exactKeys(data, ['zoom'])) return null;
      const { zoom } = data;
      return isNumberIn(zoom, MIN_ZOOM, MAX_ZOOM) ? { type: 'zoom', zoom } : null;
    }
    case 'theme': {
      if (!exactKeys(data, ['theme'])) return null;
      const { theme } = data;
      return isTheme(theme) ? { type: 'theme', theme } : null;
    }
    case 'reveal': {
      if (!exactKeys(data, ['revision', 'page', 'boxes'])) return null;
      const { revision, page, boxes } = data;
      if (!isInt(revision, 1, Number.MAX_SAFE_INTEGER) || !isInt(page, 1, MAX_PAGE)) return null;
      if (!Array.isArray(boxes) || boxes.length === 0 || boxes.length > MAX_REVEAL_BOXES) return null;
      const parsed: PdfBox[] = [];
      for (const box of boxes as unknown[]) {
        const b = parseBox(box);
        if (b === undefined) return null;
        parsed.push(b);
      }
      return { type: 'reveal', revision, page, boxes: parsed };
    }
    case 'find': {
      if (!exactKeys(data, ['op', 'query', 'matchCase', 'wholeWord'])) return null;
      const { op, query, matchCase, wholeWord } = data;
      if (op !== 'start' && op !== 'next' && op !== 'previous' && op !== 'stop') return null;
      if (typeof query !== 'string' || query.length > MAX_QUERY_LENGTH) return null;
      if (typeof matchCase !== 'boolean' || typeof wholeWord !== 'boolean') return null;
      return { type: 'find', op, query, matchCase, wholeWord };
    }
    default:
      return null;
  }
}

/** The wire form of a page message: the fields plus `v`. Numbers are rounded so the host's range checks always pass. */
export function toWire(message: PageMessage): Record<string, unknown> {
  const round = (n: number): number => Math.round(n * 1e6) / 1e6;
  switch (message.type) {
    case 'position':
      return {
        v: PDF_CHANNEL_VERSION,
        type: 'position',
        revision: message.revision,
        page: message.page,
        top: Math.min(1, Math.max(0, round(message.top))),
        left: Math.min(1, Math.max(0, round(message.left))),
      };
    case 'zoomRequest':
      return { v: PDF_CHANNEL_VERSION, type: 'zoomRequest', zoom: Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, round(message.zoom))) };
    case 'pointer':
      return {
        v: PDF_CHANNEL_VERSION,
        type: 'pointer',
        revision: message.revision,
        page: message.page,
        x: Math.min(MAX_COORDINATE, Math.max(0, round(message.x))),
        y: Math.min(MAX_COORDINATE, Math.max(0, round(message.y))),
      };
    default:
      return { v: PDF_CHANNEL_VERSION, ...message };
  }
}

/** The path of the PDF of `revision`, relative to the page (served by the host from Folio's build output folder, read-only). */
export function documentPath(revision: number): string {
  return `document/${String(revision)}.pdf`;
}
