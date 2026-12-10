/**
 * Renders a Vega or Vega-Lite spec to an SVG string, headless (folio-7aq.8; ADR 0300, 0301). Runs inside
 * the dedicated chart worker (`vegaWorker.ts`), never on the page's main thread, so a runaway spec can be
 * stopped by terminating the worker. DOM-free: it also runs in Node (the Vitest tests).
 *
 * What a spec can and cannot do here (ADR 0301):
 *
 * - **Expressions** are parsed to an AST (`ast: true`) and run by `vega-interpreter`, never compiled with
 *   `new Function`, so no `unsafe-eval` is needed or used and the page CSP is unchanged. The interpreter
 *   reaches only Vega's own expression functions and constants.
 * - **Loading** is refused: the view gets a loader whose `load`, `http` and `file` reject and whose
 *   `sanitize` (the hook for `href` and `image` URLs) returns no URL. A spec's `data.url`, `image` marks and
 *   `href` encodings therefore cannot make any request, from the worker or anywhere else. Data must be
 *   inline (`values`). The page's CSP (`connect-src 'self'`) and the host's request filter are two more
 *   gates behind this one.
 * - **Interaction** does not exist: the view is headless (`renderer: 'none'`) and only serialised once.
 *   No event listeners, no tooltips, no navigation.
 * - **Pathological specs** (huge `sequence`, `bin` or `range`, catastrophic regular expressions) are
 *   bounded by the caller's time budget (the worker is terminated) and by the size caps below.
 * - **The result is untrusted text.** The caller must sanitize it (`vega.ts`) before it enters the page.
 */
import type { Config, Loader, LoggerInterface, Spec } from 'vega';
import type { Config as VegaLiteConfig, TopLevelSpec } from 'vega-lite';

export const MAX_SPEC_CHARS = 1_048_576;
export const MAX_SVG_CHARS = 8_000_000;
/** Charts wider or taller than this (px) are refused: they would be a layout bomb, not a chart. */
export const MAX_CHART_DIMENSION = 10_000;

export type ChartLanguage = 'vega' | 'vega-lite';
export type ChartScheme = 'light' | 'dark' | 'highContrast';

/** The colours and font a chart takes from the preview theme (`--folio-md-*`, ADR 0270, 0274). */
export interface ChartTheme {
  readonly scheme: ChartScheme;
  readonly fg: string;
  readonly muted: string;
  readonly border: string;
  readonly font: string;
}

export interface ChartRequest {
  readonly id: number;
  readonly language: ChartLanguage;
  readonly source: string;
  readonly theme: ChartTheme;
}

export type ChartResponse =
  | { readonly id: number; readonly ok: true; readonly svg: string; readonly ms: number }
  | { readonly id: number; readonly ok: false; readonly error: string };

// ---- Theme -> config -----------------------------------------------------------------------------------------------

const PALETTES: Record<ChartScheme, readonly string[]> = {
  // Tableau 10, as Vega-Lite's own default.
  light: ['#4c78a8', '#f58518', '#e45756', '#72b7b2', '#54a24b', '#eeca3b', '#b279a2', '#ff9da6', '#9d755d', '#bab0ac'],
  // The same hues, lightened to hold 4.5:1 against a dark page.
  dark: ['#6ea6d9', '#ffa24a', '#ff7b79', '#86d0ca', '#78cf6d', '#f4d85a', '#d09ac0', '#ffb1b9', '#c79a7e', '#cfc8c4'],
  // Saturated, far apart: the Windows high contrast themes are black-on-white or white-on-black.
  highContrast: ['#00e5ff', '#ffff00', '#ff66ff', '#00ff00', '#ff9900', '#99ccff', '#ff6666', '#ffffff', '#cc99ff', '#66ffcc'],
};

const HEX = /^#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$/;
const RGB = /^(?:rgb|rgba|hsl|hsla)\(\s*[\d.%\s,/-]{1,80}\)$/i;
const NAMED = /^[a-zA-Z]{3,24}$/;
const FONT = /^[A-Za-z0-9 ,'"_.-]{1,200}$/;

function colourOr(value: string, fallback: string): string {
  return HEX.test(value) || RGB.test(value) || NAMED.test(value) ? value : fallback;
}

const FALLBACK: Record<ChartScheme, ChartTheme> = {
  light: { scheme: 'light', fg: '#1f2328', muted: '#59636e', border: '#d1d9e0', font: 'sans-serif' },
  dark: { scheme: 'dark', fg: '#e6edf3', muted: '#9198a1', border: '#3d444d', font: 'sans-serif' },
  highContrast: { scheme: 'highContrast', fg: '#ffffff', muted: '#ffffff', border: '#ffffff', font: 'sans-serif' },
};

/** A theme with every value checked (a hostile page value never becomes part of a config as-is). */
export function checkedTheme(theme: ChartTheme): ChartTheme {
  const base = FALLBACK[theme.scheme in FALLBACK ? theme.scheme : 'light'];
  return {
    scheme: base.scheme,
    fg: colourOr(theme.fg, base.fg),
    muted: colourOr(theme.muted, base.muted),
    border: colourOr(theme.border, base.border),
    font: FONT.test(theme.font) ? theme.font : base.font,
  };
}

/** The Vega config for a theme. The spec's own `config` is merged over it, so an author can still override. */
export function chartConfig(input: ChartTheme): Config {
  const t = checkedTheme(input);
  const palette = PALETTES[t.scheme];
  const text = { color: t.fg, font: t.font };
  const config = {
    background: 'transparent',
    font: t.font,
    view: { stroke: 'transparent' },
    range: { category: [...palette], ordinal: [...palette] },
    axis: {
      domainColor: t.muted,
      tickColor: t.muted,
      gridColor: t.border,
      labelColor: t.fg,
      titleColor: t.fg,
      labelFont: t.font,
      titleFont: t.font,
    },
    legend: { labelColor: t.fg, titleColor: t.fg, labelFont: t.font, titleFont: t.font, symbolStrokeColor: t.muted },
    title: { color: t.fg, subtitleColor: t.muted, font: t.font, subtitleFont: t.font },
    header: { labelColor: t.fg, titleColor: t.fg, labelFont: t.font, titleFont: t.font },
    text,
    mark: { color: palette[0] },
  };
  return config as unknown as Config;
}

/** A spec that paints its own background expects dark text on it: it gets the light theme's colours. */
function authorSetsBackground(spec: Record<string, unknown>): boolean {
  const own = spec['background'];
  const config = spec['config'];
  const inConfig = typeof config === 'object' && config !== null ? (config as Record<string, unknown>)['background'] : undefined;
  const value = own ?? inConfig;
  return typeof value === 'string' && value !== '' && value.toLowerCase() !== 'transparent';
}

// ---- Loading is refused --------------------------------------------------------------------------------------------

export const LOAD_REFUSED =
  'Charts in Folio cannot load data or images from a URL or a file. Put the data inline (data.values) in the spec.';

/**
 * The loader every view gets. `sanitize` resolves with no `href` (Vega's SVG renderer needs a result there:
 * a rejection crashes it), which turns link and image URLs into nothing. `load`, `http` and `file` reject.
 */
export function refusingLoader(): Loader {
  const refuse = (): Promise<never> => Promise.reject(new Error(LOAD_REFUSED));
  const loader = {
    options: {},
    load: refuse,
    http: refuse,
    file: refuse,
    sanitize: (): Promise<{ href: null }> => Promise.resolve({ href: null }),
  };
  return loader as unknown as Loader;
}

// ---- Parsing -------------------------------------------------------------------------------------------------------

function parseSpec(source: string): Record<string, unknown> {
  if (source.length > MAX_SPEC_CHARS) throw new Error(`The chart spec is larger than ${String(MAX_SPEC_CHARS / 1024)} KiB.`);
  const text = source.startsWith('﻿') ? source.slice(1) : source;
  if (text.trim().length === 0) throw new Error('The chart spec is empty. Write a Vega or Vega-Lite spec as JSON.');
  let value: unknown;
  try {
    value = JSON.parse(text, function (this: unknown, key: string, v: unknown) {
      // JSON.parse makes `__proto__` an own property (no pollution), but Vega and Vega-Lite merge objects
      // by key, so such a spec is refused outright rather than half-understood.
      if (key === '__proto__') throw new Error('a "__proto__" key is not allowed');
      return v;
    });
  } catch (e) {
    throw new Error(`The chart spec is not valid JSON: ${e instanceof Error ? e.message : String(e)}`, { cause: e });
  }

  if (typeof value !== 'object' || value === null || Array.isArray(value)) throw new Error('The chart spec must be a JSON object.');
  return value as Record<string, unknown>;
}

// ---- Rendering -----------------------------------------------------------------------------------------------------

const text = (args: unknown[]): string => args.map((a) => (a instanceof Error ? a.message : String(a))).join(' ');

/**
 * Collects what Vega would log. An error becomes the chart's error (a logged error leaves a half chart).
 * A failed load is only a warning to Vega ("Loading failed: <url>"), and the chart would silently be empty:
 * with every load refused, that warning is the error the reader needs to see.
 */
function collectingLogger(errors: string[]): LoggerInterface {
  const logger: LoggerInterface = {
    level: () => logger,
    error: (...args: unknown[]) => {
      errors.push(text(args));
      return logger;
    },
    warn: (...args: unknown[]) => {
      if (/^Loading failed/.test(text(args))) errors.push(LOAD_REFUSED);
      return logger;
    },
    info: () => logger,
    debug: () => logger,
  };
  return logger;
}

function truncate(text: string): string {
  return text.length > 600 ? `${text.slice(0, 600)}...` : text;
}

/** Renders `request` to an SVG string, or throws an Error whose message is meant for the reader. */
export async function renderChartSvg(request: Pick<ChartRequest, 'language' | 'source' | 'theme'>): Promise<string> {
  try {
    const spec = parseSpec(request.source);
    const theme = authorSetsBackground(spec) ? { ...FALLBACK.light, font: checkedTheme(request.theme).font } : request.theme;
    const config = chartConfig(theme);
    // The two libraries are separate chunks, loaded when the first chart that needs them is rendered.
    const vega = await import('vega');
    const { expressionInterpreter } = await import('vega-interpreter');
    let vegaSpec: Spec;
    if (request.language === 'vega-lite') {
      const vegaLite = await import('vega-lite');
      const silent = {
        level: () => silent,
        warn: () => silent,
        info: () => silent,
        debug: () => silent,
        error: () => silent,
      };
      // `config` is the default: the spec's own `config` wins over it.
      vegaSpec = vegaLite.compile(spec as unknown as TopLevelSpec, { config: config as unknown as VegaLiteConfig, logger: silent }).spec;
    } else {
      vegaSpec = spec;
    }

    const runtime = vega.parse(vegaSpec, config, { ast: true });
    const errors: string[] = [];
    const view = new vega.View(runtime, {
      expr: expressionInterpreter,
      renderer: 'none',
      loader: refusingLoader(),
      logger: collectingLogger(errors),
    });
    try {
      await view.runAsync();
      const svg = await view.toSVG();
      if (errors.length > 0) throw new Error(errors[0]);
      if (svg.length > MAX_SVG_CHARS) throw new Error(`The chart is too large to show (${String(Math.round(svg.length / 1_000_000))} MB of SVG).`);
      return svg;
    } finally {
      view.finalize();
    }
  } catch (e) {
    throw new Error(truncate(e instanceof Error ? e.message : String(e)), { cause: e });
  }
}
