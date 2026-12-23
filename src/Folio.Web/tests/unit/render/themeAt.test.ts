// @vitest-environment jsdom
// The theme in force at an element (folio-pq3, ADR 0614): the page's, unless a subtree such as the export stage carries its
// own; Mermaid's palette and Vega's chart theme read it there, so a light export of a dark page draws light.
import { afterEach, describe, expect, it } from 'vitest';
import { paletteAt } from '../../../src/render/mermaid';
import { themeAt } from '../../../src/render/themeAt';
import { readCssTheme } from '../../../src/render/vega';

afterEach(() => {
  document.documentElement.removeAttribute('data-folio-theme');
  document.body.replaceChildren();
});

function stage(theme: string | null): HTMLElement {
  const outer = document.createElement('div');
  outer.className = 'folio-pane-preview folio-export-stage';
  if (theme !== null) outer.setAttribute('data-folio-theme', theme);
  const block = document.createElement('div');
  outer.append(block);
  document.body.append(outer);
  return block;
}

describe('themeAt', () => {
  it.each([
    [null, null, 'light'],
    ['dark', null, 'dark'],
    ['highContrast', null, 'highContrast'],
    ['highContrastLight', null, 'highContrastLight'],
    ['dark', 'highContrastLight', 'highContrastLight'],
    ['dark', 'light', 'light'],
    ['light', 'dark', 'dark'],
    ['highContrast', 'light', 'light'],
    ['dark', 'nonsense', 'light'],
  ])('page %s, stage %s: %s', (page, own, expected) => {
    if (page !== null) document.documentElement.setAttribute('data-folio-theme', page);
    expect(themeAt(stage(own))).toBe(expected);
  });

  it('works for an element outside the document (falls back to the document root)', () => {
    document.documentElement.setAttribute('data-folio-theme', 'dark');
    expect(themeAt(document.createElement('div'))).toBe('dark');
  });

  it('is what the Mermaid palette and the Vega chart theme use', () => {
    document.documentElement.setAttribute('data-folio-theme', 'dark');
    const inStage = stage('light');
    const live = stage(null);

    expect(paletteAt(inStage).theme).toBe('light');
    expect(readCssTheme(inStage).scheme).toBe('light');
    expect(paletteAt(live).theme).toBe('dark');
    expect(readCssTheme(live).scheme).toBe('dark');
  });
});
