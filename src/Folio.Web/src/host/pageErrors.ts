/** What an `error` or `unhandledrejection` event of the window becomes in `error.report`. */
import type { ErrorReportPayload } from '../bridge/protocol';

/**
 * The browser's notice that a resize observer changed a size again and that it delivers the rest in the next frame (Resize
 * Observer specification, "deliver resize loop error"; the second text is the older one). Nothing threw and nothing is lost.
 */
const RESIZE_NOTICE = /^(?:Uncaught )?ResizeObserver loop (?:completed with undelivered notifications|limit exceeded)\.?$/;

/**
 * The report of a window `error` event, or undefined for the resize notice: a report makes the host compare the whole
 * document with the page, and WebKit gives this notice many times when the view changes. A thrown error with the same text
 * has an error object and is reported.
 */
export function windowErrorReport(e: Pick<ErrorEvent, 'message' | 'error'>): ErrorReportPayload | undefined {
  const error: unknown = e.error;
  if (!(error instanceof Error)) return RESIZE_NOTICE.test(e.message) ? undefined : { message: e.message, source: 'error' };
  return error.stack === undefined ? { message: e.message, source: 'error' } : { message: e.message, stack: error.stack, source: 'error' };
}

/**
 * The report of an unhandled rejection, or undefined when Monaco gave up a request nobody waits for any more (its
 * `CancellationError`, which its own error handler leaves out by the same two names; folio-kgc.55). Everything else is reported.
 */
export function rejectionReport(reason: unknown): ErrorReportPayload | undefined {
  if (!(reason instanceof Error)) return { message: String(reason), source: 'unhandledRejection' };
  if (reason.name === 'Canceled' && reason.message === 'Canceled') return undefined;
  return reason.stack === undefined
    ? { message: reason.message, source: 'unhandledRejection' }
    : { message: reason.message, stack: reason.stack, source: 'unhandledRejection' };
}
