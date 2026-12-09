import { beforeEach, describe, expect, it } from 'vitest';
import { setRenderState } from '../../../src/renderState';

describe('setRenderState', () => {
  beforeEach(() => {
    delete document.documentElement.dataset['folioRenderState'];
    delete document.documentElement.dataset['folioRenderSeq'];
  });

  it('sets the ARCHITECTURE 10.1 attributes on the root element', () => {
    setRenderState(document.documentElement, 'complete', 7);
    expect(document.documentElement.getAttribute('data-folio-render-state')).toBe('complete');
    expect(document.documentElement.getAttribute('data-folio-render-seq')).toBe('7');
  });

  it('overwrites a previous state', () => {
    setRenderState(document.documentElement, 'pending', 1);
    setRenderState(document.documentElement, 'complete', 2);
    expect(document.documentElement.dataset['folioRenderState']).toBe('complete');
    expect(document.documentElement.dataset['folioRenderSeq']).toBe('2');
  });
});
