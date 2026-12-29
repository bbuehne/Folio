// @ts-expect-error -- Monaco ships no types for this module; the test wants the very error it throws.
import { CancellationError as MonacoCancellationError } from 'monaco-editor/base/common/errors';
import { describe, expect, it } from 'vitest';
import { rejectionReport, windowErrorReport } from '../../src/host/pageErrors';

const CancellationError = MonacoCancellationError as new () => Error;

describe('windowErrorReport', () => {
  it.each([
    'ResizeObserver loop completed with undelivered notifications.',
    'ResizeObserver loop limit exceeded',
  ])('leaves out the browser\'s notice "%s"', (message) => {
    expect(windowErrorReport({ message, error: null })).toBeUndefined();
    expect(windowErrorReport({ message, error: undefined })).toBeUndefined();
  });

  it('reports a thrown error, whatever its text, with its stack', () => {
    const error = new Error('ResizeObserver loop limit exceeded');
    expect(windowErrorReport({ message: error.message, error })).toEqual({ message: error.message, stack: error.stack, source: 'error' });
    const bare = new Error('x');
    Reflect.set(bare, 'stack', undefined);
    expect(windowErrorReport({ message: 'x', error: bare })).toEqual({ message: 'x', source: 'error' });
  });

  it('reports other errors without an error object', () => {
    for (const message of ['Script error.', 'Uncaught 5', 'ResizeObserver loop limit exceeded in panel', 'A ResizeObserver loop limit exceeded']) {
      expect(windowErrorReport({ message, error: null }), message).toEqual({ message, source: 'error' });
    }
  });
});

describe('rejectionReport', () => {
  it('leaves out a request that Monaco cancelled', () => {
    expect(rejectionReport(new CancellationError())).toBeUndefined();
  });

  it('reports every other rejection, also one that only looks similar', () => {
    const named = new Error('Canceled');
    expect(rejectionReport(named)).toEqual({ message: 'Canceled', stack: named.stack, source: 'unhandledRejection' });
    const abort = new DOMException('The operation was aborted.', 'AbortError');
    expect(rejectionReport(abort)).toMatchObject({ message: 'The operation was aborted.', source: 'unhandledRejection' });
    const bare = new Error('x');
    Reflect.set(bare, 'stack', undefined);
    expect(rejectionReport(bare)).toEqual({ message: 'x', source: 'unhandledRejection' });
    expect(rejectionReport('Canceled')).toEqual({ message: 'Canceled', source: 'unhandledRejection' });
    expect(rejectionReport(undefined)).toEqual({ message: 'undefined', source: 'unhandledRejection' });
  });
});
