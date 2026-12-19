/**
 * The messages between the host and the capture surface page (folio-5ct, ADR 0621 second amendment). This page has no bridge:
 * the host posts `render` and `show` with `PostWebMessageAsJson`, the page answers with `ready`, `rendered` and `shown`. Nothing
 * else crosses. DOM-free so Vitest checks the validation in node; the host checks the page's answers the same way
 * (`CaptureSurfaceProtocol` in Folio.Core).
 */

/** One block to draw: what the editor page's preview drew it from. */
export interface CaptureBlock {
  /** `math`, `mermaid`, `vega` or `map`. */
  readonly kind: string;
  /** The TeX of a formula (no dollars), or the fence text of a diagram, chart or map. */
  readonly source: string;
  /** Display math (its own line); false for inline math. Diagrams, charts and maps ignore it. */
  readonly display: boolean;
  /** The fence language of a chart or map (`vega`, `vega-lite`, `geojson`, `topojson`). */
  readonly language?: string;
}

/** Host -> page: draw these blocks (replacing what was drawn before), the text column `contentWidth` CSS pixels wide. */
export interface CaptureRender {
  readonly type: 'render';
  /** Increases per message; the answers echo it. */
  readonly seq: number;
  readonly contentWidth?: number;
  readonly blocks: readonly CaptureBlock[];
}

/** Host -> page: show block `index` of the last render alone, with the marker in the colour of `step`. */
export interface CaptureShow {
  readonly type: 'show';
  readonly seq: number;
  readonly index: number;
  readonly step: number;
}

/** Page -> host: the page has loaded and listens. */
export interface CaptureReady {
  readonly type: 'ready';
}

/** Page -> host: `seq` is drawn. */
export interface CaptureRendered {
  readonly type: 'rendered';
  readonly seq: number;
  /** Per block: drawn (true), or failed, missing or of another kind (false: the host keeps its source). */
  readonly blocks: readonly boolean[];
  /** The viewport that holds every block shown alone, CSS pixels (the host sizes the surface to it, within its caps). */
  readonly neededWidth: number;
  readonly neededHeight: number;
}

/** A rectangle in CSS pixels of the viewport. */
export interface CaptureBox {
  readonly x: number;
  readonly y: number;
  readonly width: number;
  readonly height: number;
}

/** Page -> host: block `index` is on screen alone, with the marker of `step`; `box` is null when it draws nothing. */
export interface CaptureShown {
  readonly type: 'shown';
  readonly seq: number;
  readonly index: number;
  readonly step: number;
  readonly box: CaptureBox | null;
  readonly viewportWidth: number;
  readonly viewportHeight: number;
}

export type CaptureHostMessage = CaptureRender | CaptureShow;

/** The most blocks of one render (the host's `BlockPictureLimits.MaxBlocks`). */
export const MAX_CAPTURE_BLOCKS = 64;
/** The longest source of one block, characters. */
export const MAX_CAPTURE_SOURCE = 4 * 1024 * 1024;
const KINDS: ReadonlySet<string> = new Set(['math', 'mermaid', 'vega', 'map']);
const LANGUAGES: ReadonlySet<string> = new Set(['vega', 'vega-lite', 'geojson', 'topojson']);

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function isSeq(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= 1;
}

function parseBlock(value: unknown): CaptureBlock | undefined {
  if (!isRecord(value)) return undefined;
  const { kind, source, display, language } = value;
  if (typeof kind !== 'string' || !KINDS.has(kind)) return undefined;
  if (typeof source !== 'string' || source.length > MAX_CAPTURE_SOURCE) return undefined;
  if (typeof display !== 'boolean') return undefined;
  if (language !== undefined && (typeof language !== 'string' || !LANGUAGES.has(language))) return undefined;
  return typeof language === 'string' ? { kind, source, display, language } : { kind, source, display };
}

/** The message as `render` or `show`, or undefined when it is anything else or malformed (it is then ignored). */
export function parseHostMessage(data: unknown): CaptureHostMessage | undefined {
  if (!isRecord(data)) return undefined;
  if (data['type'] === 'show') {
    const { seq, index, step } = data;
    if (!isSeq(seq) || typeof index !== 'number' || !Number.isSafeInteger(index) || index < 0 || index >= MAX_CAPTURE_BLOCKS) return undefined;
    if (typeof step !== 'number' || !Number.isSafeInteger(step) || step < 0) return undefined;
    return { type: 'show', seq, index, step };
  }

  if (data['type'] !== 'render') return undefined;
  const { seq, contentWidth, blocks } = data;
  if (!isSeq(seq) || !Array.isArray(blocks) || blocks.length > MAX_CAPTURE_BLOCKS) return undefined;
  if (contentWidth !== undefined && (typeof contentWidth !== 'number' || !Number.isFinite(contentWidth) || contentWidth < 1 || contentWidth > 16384)) return undefined;
  const parsed: CaptureBlock[] = [];
  for (const block of blocks) {
    const b = parseBlock(block);
    if (b === undefined) return undefined;
    parsed.push(b);
  }

  return typeof contentWidth === 'number' ? { type: 'render', seq, contentWidth, blocks: parsed } : { type: 'render', seq, blocks: parsed };
}
