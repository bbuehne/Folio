import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type { ViewMode } from '../../../src/bridge/protocol';
import { clampSplit, createViewLayout, SPLIT_DEFAULT, SPLIT_MAX, SPLIT_MIN, type ViewLayout } from '../../../src/views/viewLayout';

describe('view layout (ADR 0170)', () => {
  let host: HTMLElement;
  let layout: ViewLayout;

  beforeEach(() => {
    host = document.createElement('main');
    document.body.append(host);
    layout = createViewLayout(host);
  });

  afterEach(() => {
    layout.dispose();
    host.remove();
  });

  const shown = (): { editor: boolean; splitter: boolean; preview: boolean } => ({
    editor: !layout.editorPane.hidden,
    splitter: !layout.splitter.hidden,
    preview: !layout.previewPane.hidden,
  });

  it('builds the editor pane, the splitter and the empty preview seam, starting in raw', () => {
    expect([...host.children]).toEqual([layout.editorPane, layout.splitter, layout.previewPane, layout.diffPane, layout.historyPane]);
    expect(layout.diffPane.hidden).toBe(true);
    expect(layout.historyPane.hidden).toBe(true);
    expect(layout.historyPane.id).toBe('folio-history');
    expect(layout.diffPane.id).toBe('folio-diff');
    expect(layout.previewPane.id).toBe('folio-preview');
    expect(layout.previewPane.dataset['folioPreviewRoot']).toBe('');
    expect(layout.previewPane.childElementCount).toBe(0);
    expect(host.dataset['folioViewMode']).toBe('raw');
    expect(layout.mode).toBe('raw');
  });

  it.each<ViewMode>(['raw', 'rendered', 'split'])('the diff pane replaces the panes of %s mode and gives them back (ADR 0351)', (mode) => {
    layout.setMode(mode);
    const before = shown();
    layout.setDiffOpen(true);
    expect(layout.diffOpen).toBe(true);
    expect(shown()).toEqual({ editor: false, splitter: false, preview: false });
    expect(layout.diffPane.hidden).toBe(false);
    expect(host.dataset['folioDiff']).toBe('open');
    expect(layout.mode).toBe(mode);
    layout.setMode(mode === 'raw' ? 'split' : 'raw'); // a mode change while the diff is open stays hidden behind it
    expect(shown()).toEqual({ editor: false, splitter: false, preview: false });
    layout.setMode(mode);
    layout.setDiffOpen(false);
    expect(shown()).toEqual(before);
    expect(layout.diffPane.hidden).toBe(true);
    expect(host.dataset['folioDiff']).toBeUndefined();
  });

  it.each<ViewMode>(['raw', 'rendered', 'split'])('the history pane covers the panes of %s mode, with or without a diff, and gives back exactly what was there (ADR 0833)', (mode) => {
    layout.setMode(mode);
    layout.setSplitRatio(0.4);
    for (const withDiff of [false, true]) {
      layout.setDiffOpen(withDiff);
      const before = { ...shown(), diff: !layout.diffPane.hidden, ratio: layout.splitRatio, mode: layout.mode, flag: host.dataset['folioDiff'] };
      layout.setHistoryOpen(true);
      expect(layout.historyOpen).toBe(true);
      expect(shown()).toEqual({ editor: false, splitter: false, preview: false });
      expect(layout.diffPane.hidden).toBe(true);
      expect(layout.historyPane.hidden).toBe(false);
      expect(host.dataset['folioHistory']).toBe('open');
      layout.setHistoryOpen(false);
      expect({ ...shown(), diff: !layout.diffPane.hidden, ratio: layout.splitRatio, mode: layout.mode, flag: host.dataset['folioDiff'] }).toEqual(before);
      expect(layout.historyPane.hidden).toBe(true);
      expect(host.dataset['folioHistory']).toBeUndefined();
    }
  });

  it.each<[ViewMode, { editor: boolean; splitter: boolean; preview: boolean }]>([
    ['raw', { editor: true, splitter: false, preview: false }],
    ['rendered', { editor: false, splitter: false, preview: true }],
    ['split', { editor: true, splitter: true, preview: true }],
  ])('%s shows the right panes', (mode, expected) => {
    layout.setMode(mode === 'raw' ? 'split' : 'raw'); // leave and come back, so a change is applied
    layout.setMode(mode);
    expect(shown()).toEqual(expected);
    expect(host.dataset['folioViewMode']).toBe(mode);
    expect(layout.mode).toBe(mode);
  });

  it('keeps the editor pane in the DOM in every mode (the Monaco instance survives)', () => {
    for (const mode of ['rendered', 'split', 'raw'] as const) {
      layout.setMode(mode);
      expect(layout.editorPane.isConnected).toBe(true);
    }
  });

  it('gives the editor its share of the width in split mode only', () => {
    layout.setMode('split');
    expect(layout.editorPane.style.flex).toBe('0 0 50%');
    layout.setSplitRatio(0.3);
    expect(layout.editorPane.style.flex).toBe('0 0 30%');
    layout.setMode('raw');
    expect(layout.editorPane.style.flex).toBe('1 1 auto');
    layout.setMode('split');
    expect(layout.splitRatio).toBe(0.3);
  });

  it('clamps the split ratio', () => {
    expect(clampSplit(0)).toBe(SPLIT_MIN);
    expect(clampSplit(1)).toBe(SPLIT_MAX);
    expect(clampSplit(Number.NaN)).toBe(SPLIT_DEFAULT);
    layout.setSplitRatio(5);
    expect(layout.splitRatio).toBe(SPLIT_MAX);
  });

  it('moves the splitter with the arrow keys, Home, End and Enter', () => {
    layout.setMode('split');
    const press = (key: string): KeyboardEvent => {
      const e = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
      layout.splitter.dispatchEvent(e);
      return e;
    };
    expect(press('ArrowLeft').defaultPrevented).toBe(true);
    expect(layout.splitRatio).toBe(0.48);
    press('ArrowRight');
    press('ArrowRight');
    expect(layout.splitRatio).toBe(0.52);
    press('Home');
    expect(layout.splitRatio).toBe(SPLIT_MIN);
    press('End');
    expect(layout.splitRatio).toBe(SPLIT_MAX);
    press('Enter');
    expect(layout.splitRatio).toBe(SPLIT_DEFAULT);
    expect(press('KeyA').defaultPrevented).toBe(false);
    expect(layout.splitter.getAttribute('aria-valuenow')).toBe('50');
  });

  it('dispose removes the panes and the mode attribute', () => {
    layout.dispose();
    expect(host.childElementCount).toBe(0);
    expect(host.dataset['folioViewMode']).toBeUndefined();
  });
});
