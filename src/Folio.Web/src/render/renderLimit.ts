/**
 * How long one Markdown render may take, and when a document that took too long is tried again (folio-927.6, ADR 0862).
 * DOM-free.
 *
 * The limit only ends work that would otherwise never end: it is far above what any document needs on a slow, busy machine.
 * It grows with the text, because the preview size limit is a setting. Measured in Node on the development machine for 1 MiB
 * of text: prose 2.6 s, code 2.3 s, a table 5.5 s, 70,000 formulas 10 s, one deeply nested list 16 s (2 MiB: 57 s).
 */

/** The part of the limit every document gets: loading the worker, KaTeX and grammars, and small documents. */
export const RENDER_LIMIT_BASE_MS = 30_000;
/** Added per MiB (2^20 UTF-16 units) of text. */
export const RENDER_LIMIT_PER_MIB_MS = 60_000;

export function renderLimitMs(textLength: number): number {
  return RENDER_LIMIT_BASE_MS + Math.ceil((textLength / (1024 * 1024)) * RENDER_LIMIT_PER_MIB_MS);
}

/** A render the page no longer wants (another document opened) gets this long to end before its worker is stopped. */
export const ABANDONED_LIMIT_MS = 2_000;

/** The render was stopped at its limit; its worker is gone. */
export class RenderTimeoutError extends Error {
  readonly limitMs: number;

  constructor(limitMs: number) {
    super(`This document takes too long to show (longer than ${String(Math.round(limitMs / 1000))} s).`);
    this.name = 'RenderTimeoutError';
    this.limitMs = limitMs;
  }
}

/** After a render was stopped, the next one waits until the text was left alone for this long ... */
export const RETRY_QUIET_MS = 2_000;
/** ... or, when it never is, until this long after the first change. */
export const RETRY_QUIET_MAX_MS = 10_000;
/** The longest pause after a stopped render. */
export const RETRY_PAUSE_MAX_MS = 10 * 60_000;
/** A retry that is further away than this does not keep the page waiting: the pane says that it is paused. */
export const RETRY_PENDING_MS = RETRY_QUIET_MAX_MS;

/**
 * The pause after the `count`-th render in a row that was stopped at `limitMs`: none after the first (the next change is
 * tried as soon as the text is left alone), then once, twice, four times ... the time just spent, so a document that keeps
 * being rewritten uses less and less of a core.
 */
export function retryPauseMs(count: number, limitMs: number): number {
  return count <= 1 ? 0 : Math.min(RETRY_PAUSE_MAX_MS, limitMs * 2 ** (count - 2));
}
