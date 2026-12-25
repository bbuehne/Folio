import { describe, expect, it } from 'vitest';
import { windowErrorReport } from '../../src/host/pageErrors';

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
