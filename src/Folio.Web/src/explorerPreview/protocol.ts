/**
 * The one message the Explorer preview handler sends its page (folio-4x5.4, ADR 0736). This page has no bridge: the
 * handler posts `show` with `PostWebMessageAsJson`, the page renders and answers `rendered` with the same `seq`. Nothing
 * else crosses. DOM-free so Vitest checks the validation in node.
 */

export type ExplorerTheme = 'light' | 'dark' | 'highContrast' | 'highContrastLight';

/** Handler -> page: show this document (or this notice instead of a document). */
export interface ExplorerPreviewShow {
  readonly type: 'show';
  /** Increases per message; `rendered` echoes it. */
  readonly seq: number;
  readonly theme: ExplorerTheme;
  /** The Markdown text. Absent when {@link notice} is set. */
  readonly text?: string;
  /** A plain-text notice shown instead of a rendering (too large, unreadable, not text). */
  readonly notice?: string;
  /** `https://doc-<16 hex>.folio.invalid/` when the handler serves the document's folder (images), else absent. */
  readonly resourceBase?: string;
}

/** Page -> handler: `seq` is drawn (async blocks and images settled, or the notice is shown). */
export interface ExplorerPreviewRendered {
  readonly type: 'rendered';
  readonly seq: number;
  /** Async blocks that rendered as an error box (a bad formula or diagram). */
  readonly blockErrors: number;
}

/** The largest text the page accepts in one message (the handler's own cap is lower; this only bounds a bad message). */
export const MAX_TEXT_CHARS = 64 * 1024 * 1024;
const MAX_NOTICE_CHARS = 2000;
const THEMES: ReadonlySet<string> = new Set(['light', 'dark', 'highContrast', 'highContrastLight']);
const RESOURCE_BASE = /^https:\/\/doc-[0-9a-f]{16}\.folio\.invalid\/$/;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/** The message as `show`, or undefined when it is anything else or malformed (it is then ignored). */
export function parseShow(data: unknown): ExplorerPreviewShow | undefined {
  if (!isRecord(data) || data['type'] !== 'show') return undefined;
  const { seq, theme, text, notice, resourceBase } = data;
  if (typeof seq !== 'number' || !Number.isSafeInteger(seq) || seq < 1) return undefined;
  if (typeof theme !== 'string' || !THEMES.has(theme)) return undefined;
  if (typeof text === 'string') {
    if (notice !== undefined || text.length > MAX_TEXT_CHARS) return undefined; // exactly one of text and notice
  } else if (typeof notice !== 'string' || text !== undefined) return undefined;
  if (resourceBase !== undefined && (typeof resourceBase !== 'string' || !RESOURCE_BASE.test(resourceBase))) return undefined;
  return {
    type: 'show',
    seq,
    theme: theme as ExplorerTheme,
    ...(typeof text === 'string' ? { text } : { notice: (notice as string).slice(0, MAX_NOTICE_CHARS) }),
    ...(typeof resourceBase === 'string' ? { resourceBase } : {}),
  };
}
