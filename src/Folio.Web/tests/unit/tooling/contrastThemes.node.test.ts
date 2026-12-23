/**
 * The two high contrast themes in the stylesheets (ADR 0270, 0879): each place that styles the dark one styles the light one too,
 * with the same properties, and the reading colours hold 7:1 on their page. Read from the files, so a new component cannot
 * forget one of them.
 */
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { DEFAULT_PALETTES, type MermaidPalette, themeVariables } from '../../../src/render/mermaidConfig';
import { chartConfig } from '../../../src/render/vegaRender';

const SRC = resolve(import.meta.dirname, '../../../src');
const FILES = readdirSync(SRC, { recursive: true, encoding: 'utf8' }).filter((f) => f.endsWith('.css'));

/** Rules of `css` for exactly `theme`: what the selector styles besides the theme -> its declarations. */
function rules(css: string, theme: string): Map<string, Map<string, string>> {
  const out = new Map<string, Map<string, string>>();
  for (const [, selector = '', body = ''] of css.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
    for (const part of selector.split(',')) {
      const token = `[data-folio-theme='${theme}']`;
      if (!part.includes(token)) continue;
      const key = part.replace(token, '[theme]').trim();
      const declarations = out.get(key) ?? new Map<string, string>();
      for (const d of body.split(';')) {
        const colon = d.indexOf(':');
        if (colon > 0) declarations.set(d.slice(0, colon).trim(), d.slice(colon + 1).trim());
      }
      out.set(key, declarations);
    }
  }
  return out;
}

function luminance(hex: string): number {
  const [r = 0, g = 0, b = 0] = [1, 3, 5].map((i) => {
    const v = Number.parseInt(hex.slice(i, i + 2), 16) / 255;
    return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function contrast(a: string, b: string): number {
  const [low = 0, high = 0] = [luminance(a), luminance(b)].sort((x, y) => x - y);
  return (high + 0.05) / (low + 0.05);
}

describe('high contrast themes', () => {
  // The printed sheet: dark paints it, white paper needs nothing (document.ts `PAGE_BACKGROUND`).
  const files = FILES.filter((f) => !f.endsWith('export.css'));

  it('style the same things with the same properties in every stylesheet', () => {
    let seen = 0;
    for (const file of files) {
      const css = readFileSync(join(SRC, file), 'utf8');
      const names = (theme: string): [string, string[]][] => [...rules(css, theme)].map(([k, v]) => [k, [...v.keys()].sort()] as [string, string[]]).sort((a, b) => a[0].localeCompare(b[0]));
      const dark = names('highContrast');
      seen += dark.length;
      expect(names('highContrastLight'), file).toEqual(dark);
    }
    expect(seen).toBeGreaterThan(10);
  });

  const preview = readFileSync(join(SRC, 'render/preview.css'), 'utf8');
  it.each(['highContrast', 'highContrastLight'] as const)('%s: text, accents and code colours reach 7:1 on the page', (theme) => {
    const palette = rules(preview, theme).get('html[theme] .folio-pane-preview');
    const bg = palette?.get('--folio-md-bg') ?? '';
    const colours = [...(palette ?? [])].filter(([name, value]) => name.startsWith('--folio-md-') && /^#[0-9a-f]{6}$/.test(value) && !/-(?:bg|stripe|mark|pre-bg)$/.test(name));
    expect(colours.length).toBeGreaterThan(18);
    for (const [name, value] of colours) expect(contrast(value, bg), name).toBeGreaterThanOrEqual(7);
    expect(contrast(palette?.get('--folio-md-fg') ?? '', palette?.get('--folio-md-mark') ?? ''), 'marked text').toBeGreaterThanOrEqual(7);
  });

  it.each(['highContrast', 'highContrastLight'] as const)('%s: diagram defaults are the stylesheet colours, and series labels reach 4.5:1', (theme) => {
    const palette = rules(preview, theme).get('html[theme] .folio-pane-preview');
    const p = DEFAULT_PALETTES[theme];
    const names: Partial<Record<keyof MermaidPalette, string>> = { preBg: 'pre-bg' };
    for (const key of ['bg', 'fg', 'muted', 'border', 'preBg', 'stripe', 'link', 'note', 'tip', 'important', 'warning', 'caution', 'error'] as const) {
      expect(p[key], key).toBe(palette?.get(`--folio-md-${names[key] ?? key}`));
    }

    const vars = themeVariables(p);
    expect(vars['darkMode']).toBe(theme === 'highContrast');
    for (let i = 0; i < 12; i++) expect(contrast(String(vars[`cScale${String(i)}`]), String(vars[`cScaleLabel${String(i)}`])), `series ${String(i)}`).toBeGreaterThanOrEqual(4.5);
  });

  it.each([['highContrast', '#000000'], ['highContrastLight', '#ffffff']] as const)('%s: chart series are ten different colours that hold 7:1', (scheme, bg) => {
    const config = chartConfig({ scheme, fg: '', muted: '', border: '', font: '' }) as { range: { category: string[] }; axis: { labelColor: string } };
    expect(new Set(config.range.category).size).toBe(10);
    for (const c of config.range.category) expect(contrast(c, bg), c).toBeGreaterThanOrEqual(7);
    expect(contrast(config.axis.labelColor, bg)).toBe(21);
  });
});
