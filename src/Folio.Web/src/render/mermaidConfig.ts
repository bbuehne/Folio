/**
 * Mermaid's configuration in Folio (folio-7aq.7; ADR 0291, 0292). DOM-free: used by the page renderer
 * (`mermaid.ts`), by unit tests in node, and by `scripts/record-mermaid.ts` (which records real Mermaid output for
 * the scope tests).
 *
 * Three parts:
 *
 * 1. **The site configuration** Folio passes to `mermaid.initialize` before every render
 *    ({@link mermaidSiteConfig}). Security keys are fixed here and nowhere else: `securityLevel: 'strict'` (no click
 *    callbacks, Mermaid's own DOMPurify on labels and on the SVG), `htmlLabels: false` (labels are SVG `text`, no
 *    `foreignObject`), the `dagre` layout (ELK is not bundled, ADR 0295), `theme: 'base'` with variables derived from
 *    the preview's `--folio-md-*` colours ({@link themeVariables}), `suppressErrorRendering` (a syntax error throws;
 *    Folio shows its own error box), and Mermaid's `secure` list extended so that a diagram's text can change none of
 *    them even if Folio's own filter missed one.
 * 2. **The document's configuration** (`%%{init: ...}%%` directives and front matter `config:`) is taken out of the
 *    source by Folio ({@link prepareMermaidSource}) and filtered by an allowlist ({@link filterDocumentConfig}):
 *    layout and spacing options of each diagram type, as booleans, bounded numbers and short plain strings. Never
 *    anything about security, themes, fonts, CSS, HTML, URLs, links, icons or callbacks.
 * 3. **The palette** a diagram is drawn with, read from the preview's CSS variables on the page and validated here
 *    ({@link normalizePalette}); its key is part of the render cache key, so a theme change renders anew.
 */
import { parse as parseYaml, stringify as stringifyYaml } from 'yaml';

/** The longest diagram source Folio renders (UTF-16 units); Mermaid's own `maxTextSize` is the same. */
export const MAX_MERMAID_SOURCE = 50_000;
/** Mermaid's `maxEdges`: a flowchart with more edges is refused by Mermaid with an error. */
export const MAX_MERMAID_EDGES = 500;

// ---- Palette -----------------------------------------------------------------------------------

/** The colours (and font) a diagram is drawn with: the preview's `--folio-md-*` values for the current theme. */
export interface MermaidPalette {
  readonly theme: 'light' | 'dark' | 'highContrast' | 'highContrastLight';
  readonly bg: string;
  readonly fg: string;
  readonly muted: string;
  readonly border: string;
  readonly preBg: string;
  readonly stripe: string;
  readonly link: string;
  readonly note: string;
  readonly tip: string;
  readonly important: string;
  readonly warning: string;
  readonly caution: string;
  readonly error: string;
  readonly font: string;
}

const FONT = "'Segoe UI Variable Text', 'Segoe UI', system-ui, -apple-system, 'Noto Sans', Helvetica, Arial, sans-serif";

/** `preview.css`'s values (ADR 0270), used when a variable is missing or not a plain colour. */
export const DEFAULT_PALETTES: Readonly<Record<MermaidPalette['theme'], MermaidPalette>> = {
  light: {
    theme: 'light', bg: '#ffffff', fg: '#1f2328', muted: '#59636e', border: '#d1d9e0', preBg: '#f6f8fa', stripe: '#f6f8fa',
    link: '#0969da', note: '#0969da', tip: '#1a7f37', important: '#8250df', warning: '#8a5c00', caution: '#d1242f', error: '#d1242f', font: FONT,
  },
  dark: {
    theme: 'dark', bg: '#1e1e1e', fg: '#d4d4d4', muted: '#9198a1', border: '#3d444d', preBg: '#252526', stripe: '#252526',
    link: '#4493f8', note: '#4493f8', tip: '#3fb950', important: '#ab7df8', warning: '#d29922', caution: '#f85149', error: '#f85149', font: FONT,
  },
  highContrast: {
    theme: 'highContrast', bg: '#000000', fg: '#ffffff', muted: '#ffffff', border: '#ffffff', preBg: '#000000', stripe: '#000000',
    link: '#ffff00', note: '#4dc3ff', tip: '#3fe33f', important: '#d6a2ff', warning: '#ffb000', caution: '#ff7070', error: '#ff7070', font: FONT,
  },
  highContrastLight: {
    theme: 'highContrastLight', bg: '#ffffff', fg: '#000000', muted: '#000000', border: '#000000', preBg: '#ffffff', stripe: '#ffffff',
    link: '#0f4a85', note: '#0f4a85', tip: '#0b5c0b', important: '#5c1fa3', warning: '#7a3e00', caution: '#a1000f', error: '#a1000f', font: FONT,
  },
};

const HEX_COLOR = /^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/;
/** Font stacks: names, quotes, commas, spaces, hyphens. No functions, no escapes, no semicolons. */
const FONT_STACK = /^[A-Za-z0-9 ,'"_-]{1,300}$/;

const COLOR_KEYS = ['bg', 'fg', 'muted', 'border', 'preBg', 'stripe', 'link', 'note', 'tip', 'important', 'warning', 'caution', 'error'] as const;
type ColorKey = (typeof COLOR_KEYS)[number];

function expandHex(value: string): string {
  const v = value.toLowerCase();
  return v.length === 4 ? `#${v[1] ?? ''}${v[1] ?? ''}${v[2] ?? ''}${v[2] ?? ''}${v[3] ?? ''}${v[3] ?? ''}` : v;
}

/**
 * A palette from raw CSS variable values (as `getPropertyValue` returns them): each colour must be a hex colour
 * (`#rgb` or `#rrggbb`), the font a plain font stack; anything else takes the theme's default. Folio's own
 * variables are hex; a user stylesheet (ADR 0271) may set others, which then fall back rather than reach Mermaid.
 */
export function normalizePalette(theme: MermaidPalette['theme'], raw: Partial<Record<ColorKey | 'font', string>>): MermaidPalette {
  const base = DEFAULT_PALETTES[theme];
  const out: Record<string, string> = { theme };
  for (const key of COLOR_KEYS) {
    const value = raw[key]?.trim() ?? '';
    out[key] = HEX_COLOR.test(value) ? expandHex(value) : base[key];
  }

  const font = raw.font?.trim() ?? '';
  out['font'] = FONT_STACK.test(font) ? font : base.font;
  return out as unknown as MermaidPalette;
}

/** A stable key for the render cache. */
export function paletteKey(p: MermaidPalette): string {
  return [p.theme, ...COLOR_KEYS.map((k) => p[k]), p.font].join('|');
}

function channels(hex: string): [number, number, number] {
  const n = Number.parseInt(hex.slice(1), 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

/** `amount` (0..1) of `color` over `base`, as `#rrggbb`. */
export function mix(color: string, base: string, amount: number): string {
  const a = channels(color);
  const b = channels(base);
  const out = a.map((c, i) => Math.round(c * amount + (b[i] ?? 0) * (1 - amount)));
  return `#${out.map((c) => c.toString(16).padStart(2, '0')).join('')}`;
}

/**
 * Mermaid `base` theme variables derived from the palette (ADR 0293). Light and dark: tinted node fills (the accent
 * colours mixed into the page background), accent borders, muted lines. High contrast: fills in the page
 * colour (black or white), borders, lines and text in the text colour; series colours are the high-contrast accents, which
 * reach at least 7:1 on the page.
 */
export function themeVariables(p: MermaidPalette): Record<string, unknown> {
  const hc = p.theme === 'highContrast' || p.theme === 'highContrastLight';
  const dark = p.theme === 'dark' || p.theme === 'highContrast';
  const tint = dark ? 0.22 : 0.12;
  const fill = (accent: string): string => (hc ? p.bg : mix(accent, p.bg, tint));
  const series = [p.note, p.tip, p.important, p.warning, p.caution, p.link, mix(p.note, p.tip, 0.5), mix(p.important, p.caution, 0.5), mix(p.warning, p.tip, 0.5), mix(p.note, p.important, 0.5), mix(p.caution, p.warning, 0.5), p.muted];
  const seriesFill = series.map((c) => (hc ? c : mix(c, p.bg, dark ? 0.45 : 0.35)));
  const vars: Record<string, unknown> = {
    darkMode: dark,
    background: p.bg,
    fontFamily: p.font,
    fontSize: '16px',
    primaryColor: fill(p.note),
    primaryTextColor: p.fg,
    primaryBorderColor: hc ? p.fg : p.note,
    secondaryColor: fill(p.tip),
    secondaryTextColor: p.fg,
    secondaryBorderColor: hc ? p.fg : p.tip,
    tertiaryColor: hc ? p.bg : p.stripe,
    tertiaryTextColor: p.fg,
    tertiaryBorderColor: hc ? p.fg : p.border,
    mainBkg: fill(p.note),
    nodeBorder: hc ? p.fg : p.note,
    lineColor: hc ? p.fg : p.muted,
    textColor: p.fg,
    titleColor: p.fg,
    nodeTextColor: p.fg,
    clusterBkg: hc ? p.bg : p.stripe,
    clusterBorder: hc ? p.fg : p.border,
    edgeLabelBackground: p.bg,
    labelBackground: p.bg,
    noteBkgColor: fill(p.warning),
    noteTextColor: p.fg,
    noteBorderColor: hc ? p.fg : p.warning,
    // The ring of 'zero or more' on an entity relationship line: Mermaid fixes it to white, a solid dot on a dark page.
    erMarkerFill: p.bg,
    errorBkgColor: fill(p.error),
    errorTextColor: p.error,
    pieTitleTextColor: p.fg,
    pieSectionTextColor: p.fg,
    pieLegendTextColor: p.fg,
    pieStrokeColor: p.bg,
    pieOuterStrokeColor: hc ? p.fg : p.border,
    quadrantTitleFill: p.fg,
    quadrantPointTextFill: p.fg,
    quadrantXAxisTextFill: p.fg,
    quadrantYAxisTextFill: p.fg,
    quadrant1TextFill: p.fg,
    quadrant2TextFill: p.fg,
    quadrant3TextFill: p.fg,
    quadrant4TextFill: p.fg,
    quadrantPointFill: hc ? p.fg : p.note,
    quadrantInternalBorderStrokeFill: hc ? p.fg : p.border,
    quadrantExternalBorderStrokeFill: hc ? p.fg : p.border,
  };
  seriesFill.forEach((c, i) => {
    vars[`pie${String(i + 1)}`] = c;
    vars[`cScale${String(i)}`] = c;
    vars[`cScaleLabel${String(i)}`] = hc ? p.bg : p.fg;
  });
  // A timeline's arrow and connectors take the label colour of the twelfth series, which in high contrast is the page
  // colour: they would not show. That one series is text on the page colour instead, readable both ways.
  if (hc) {
    vars['cScale11'] = p.bg;
    vars['cScaleLabel11'] = p.fg;
  }

  series.slice(0, 8).forEach((c, i) => {
    vars[`git${String(i)}`] = c;
    vars[`gitBranchLabel${String(i)}`] = hc ? p.bg : p.bg;
  });
  // XY charts: the accents themselves (Mermaid's base palette starts with near-white bars, invisible on light).
  vars['xyChart'] = { plotColorPalette: series.slice(0, 10).join(','), backgroundColor: p.bg };
  if (hc) vars['quadrant1Fill'] = vars['quadrant2Fill'] = vars['quadrant3Fill'] = vars['quadrant4Fill'] = p.bg;
  return vars;
}

// ---- Site configuration ------------------------------------------------------------------------

/**
 * Keys a diagram's text can never set (Mermaid's `secure` list, ADR 0292): Mermaid's own six plus every key
 * Folio fixes. Mermaid deletes them from directives and front matter at every depth. Folio removes all
 * directives before Mermaid sees the text anyway; this is the second layer.
 */
export const SECURE_KEYS: readonly string[] = [
  'secure', 'securityLevel', 'startOnLoad', 'maxTextSize', 'suppressErrorRendering', 'maxEdges',
  'theme', 'themeVariables', 'themeCSS', 'fontFamily', 'altFontFamily', 'darkMode', 'htmlLabels', 'dompurifyConfig',
  'arrowMarkerAbsolute', 'legacyMathML', 'forceLegacyMathML', 'deterministicIds', 'deterministicIDSeed', 'elk',
  'logLevel', 'wrap', 'look', 'layout', 'handDrawnSeed',
];

/** Layouts a document may choose (ADR 0292). ELK is an optional Mermaid plugin Folio does not ship (ADR 0883). */
export const DOCUMENT_LAYOUTS: ReadonlySet<string> = new Set(['dagre', 'layered', 'cose-bilkent']);
/** `handDrawn` is drawn by Mermaid's hand-drawn plugin. Mermaid 13 made `neo` part of its themes, and Folio sets the theme. */
const LOOKS: ReadonlySet<string> = new Set(['classic', 'handDrawn']);

export type MermaidSiteConfig = Record<string, unknown>;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/** `b` deep-merged into a copy of `a` (records only; arrays and scalars are replaced). */
export function deepMerge(a: Record<string, unknown>, b: Record<string, unknown>): Record<string, unknown> {
  const out: Record<string, unknown> = { ...a };
  for (const [key, value] of Object.entries(b)) {
    const prior = out[key];
    out[key] = isRecord(prior) && isRecord(value) ? deepMerge(prior, value) : value;
  }

  return out;
}

/**
 * The configuration for `mermaid.initialize`: Folio's defaults, then the document's filtered configuration, then
 * every security-relevant key again (so nothing a document says can change them, whatever the filter let through).
 */
export function mermaidSiteConfig(palette: MermaidPalette, documentConfig: Record<string, unknown> = {}, width?: number): MermaidSiteConfig {
  const defaults: Record<string, unknown> = {
    layout: 'dagre',
    handDrawnSeed: 1,
    wrap: false,
    markdownAutoWrap: true,
    fontSize: 16,
    // Mermaid 13 no longer looks at the page: without this a Gantt chart is laid out 1200 px wide and then scaled down.
    ...(width === undefined ? {} : { gantt: { useWidth: width } }),
  };
  const fixed: Record<string, unknown> = {
    startOnLoad: false,
    securityLevel: 'strict',
    htmlLabels: false,
    theme: 'base',
    themeVariables: themeVariables(palette),
    fontFamily: palette.font,
    altFontFamily: palette.font,
    darkMode: palette.theme !== 'light',
    suppressErrorRendering: true,
    maxTextSize: MAX_MERMAID_SOURCE,
    maxEdges: MAX_MERMAID_EDGES,
    deterministicIds: false,
    arrowMarkerAbsolute: false,
    legacyMathML: false,
    forceLegacyMathML: false,
    logLevel: 5,
    secure: [...SECURE_KEYS],
  };
  const merged = deepMerge(deepMerge(defaults, documentConfig), fixed);
  // A document's per-diagram `htmlLabels` (deprecated `flowchart.htmlLabels`) is refused by the filter; make sure.
  for (const value of Object.values(merged)) if (isRecord(value)) delete value['htmlLabels'];
  return merged;
}

// ---- The document's configuration (ADR 0292) -------------------------------------------------------

/** Per-diagram configuration sections a document may set. */
export const DOCUMENT_SECTIONS: ReadonlySet<string> = new Set([
  'flowchart', 'swimlane', 'agentflow', 'sequence', 'gantt', 'journey', 'class', 'state', 'er', 'pie', 'quadrantChart',
  'xyChart', 'requirement', 'mindmap', 'ishikawa', 'kanban', 'timeline', 'gitGraph', 'c4', 'sankey', 'block', 'packet',
  'treeView', 'architecture', 'eventmodeling', 'radar', 'usecase', 'venn', 'cynefin', 'treemap', 'grid', 'layered',
]);

/** Key names refused at every depth: anything about security, styling by CSS, fonts, HTML, URLs, links, icons, scripts. */
const DENIED_KEY = /fontfamily|html|css|style|url|href|link|icon|image|img|callback|click|secur|theme|renderer|sanitiz|purify|script|menu|absolute|ticket|proto|constr|^__/i;
const KEY = /^[A-Za-z][A-Za-z0-9_]{0,63}$/;
/** Plain strings: words, numbers, colours (`#abc`, `rgb(1, 2, 3)`), date formats (`%Y-%m-%d`). */
const PLAIN = /^[A-Za-z0-9 _.,:%#()+\-/]{0,100}$/;
const DANGEROUS = /url\s*\(|expression\s*\(|javascript:|data:|@import/i;
const MAX_NUMBER = 10_000;
const MAX_KEYS = 64;
const MAX_DEPTH = 3;

function scalar(value: unknown): string | number | boolean | undefined {
  if (typeof value === 'boolean') return value;
  if (typeof value === 'number') return Number.isFinite(value) && Math.abs(value) <= MAX_NUMBER ? value : undefined;
  if (typeof value === 'string') return PLAIN.test(value) && !DANGEROUS.test(value) ? value : undefined;
  return undefined;
}

function layoutValue(key: string, value: unknown): unknown {
  if (key === 'layout' || key === 'layoutAlgorithm') return typeof value === 'string' && DOCUMENT_LAYOUTS.has(value) ? value : undefined;
  if (key === 'look') return typeof value === 'string' && LOOKS.has(value) ? value : undefined;
  return null; // not a layout key
}

function filterValue(key: string, value: unknown, depth: number): unknown {
  const special = layoutValue(key, value);
  if (special !== null) return special;
  if (Array.isArray(value)) {
    if (value.length > MAX_KEYS) return undefined;
    const kept = value.map(scalar);
    return kept.every((v) => v !== undefined) ? kept : undefined;
  }

  if (isRecord(value)) return depth >= MAX_DEPTH ? undefined : filterObject(value, depth + 1);
  return scalar(value);
}

function filterObject(raw: Record<string, unknown>, depth: number): Record<string, unknown> | undefined {
  const out: Record<string, unknown> = {};
  let count = 0;
  for (const [key, value] of Object.entries(raw)) {
    if (!KEY.test(key) || DENIED_KEY.test(key)) continue;
    if (++count > MAX_KEYS) break;
    const kept = filterValue(key, value, depth);
    if (kept !== undefined) out[key] = kept;
  }

  return Object.keys(out).length === 0 ? undefined : out;
}

/**
 * The part of a document's Mermaid configuration Folio honours (ADR 0292). Top level: `layout` (dagre, layered,
 * cose-bilkent), `look` (classic, handDrawn), `handDrawnSeed`, `fontSize` (8 to 48), `wrap`,
 * `markdownAutoWrap`, and the per-diagram sections in {@link DOCUMENT_SECTIONS}. Inside a section: keys not matching
 * the deny pattern, with booleans, numbers up to 10,000 in magnitude, plain strings up to 100 characters, arrays of
 * those, nested at most three levels. Everything else is dropped silently (as Mermaid drops unknown keys).
 */
export function filterDocumentConfig(raw: unknown): Record<string, unknown> {
  if (!isRecord(raw)) return {};
  const out: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(raw)) {
    switch (key) {
      case 'layout':
      case 'look': {
        const v = layoutValue(key, value);
        if (v !== undefined) out[key] = v;
        break;
      }
      case 'handDrawnSeed':
        if (typeof value === 'number' && Number.isInteger(value) && value >= 0 && value <= 2 ** 31) out[key] = value;
        break;
      case 'fontSize':
        if (typeof value === 'number' && Number.isFinite(value) && value >= 8 && value <= 48) out[key] = value;
        break;
      case 'wrap':
      case 'markdownAutoWrap':
        if (typeof value === 'boolean') out[key] = value;
        break;
      default:
        if (DOCUMENT_SECTIONS.has(key) && isRecord(value)) {
          const section = filterObject(value, 1);
          if (section !== undefined) out[key] = section;
        }
    }
  }

  return out;
}

// ---- Source preparation ------------------------------------------------------------------------

/** A source Folio refuses before Mermaid sees it (too long, front matter that is not YAML). */
export class MermaidSourceError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'MermaidSourceError';
  }
}

export interface PreparedMermaidSource {
  /** The text Mermaid renders: no directives, front matter without `config`. Line numbers are kept. */
  readonly text: string;
  /** The document's configuration after {@link filterDocumentConfig}. */
  readonly config: Record<string, unknown>;
}

/**
 * Mermaid's directive pattern (12.4.1; Mermaid 13 reads the same forms) (`src/diagram-api/regexes.ts`, MIT): `%%{type: args}%%` or `%%{type}%%`.
 * Folio removes every match, exactly as Mermaid's own `removeDirectives` would, after reading `init`/`initialize`
 * arguments and `wrap`.
 */
const DIRECTIVE = /%{2}{\s*(?:(\w+)\s*:|(\w+))\s*(?:(\w+)|((?:(?!}%{2}).|\r?\n)*))?\s*(?:}%{2})?/gi;

/**
 * Mermaid's front matter matcher (12.4.1; what may come before the block in Mermaid 13 is {@link BEFORE_FRONT_MATTER}) (`matchFrontMatter` in `src/diagram-api/regexes.ts`, MIT), so Folio finds
 * exactly the front matter Mermaid would: an optional indent, `---`, a line break, the body, and the last line
 * that is the indent plus `---`.
 */
export function matchFrontMatter(text: string): { indent: string; body: string; length: number } | undefined {
  const isSpace = (c: string | undefined): boolean => c !== undefined && /\s/.test(c);
  const isBreak = (c: string | undefined): boolean => c === '\n' || c === '\r';
  let cursor = 0;
  while (cursor < text.length && isSpace(text[cursor]) && !isBreak(text[cursor])) cursor++;
  const indent = text.slice(0, cursor);
  if (!text.startsWith('---', cursor)) return undefined;
  const openingEnds: number[] = [];
  for (let i = cursor + 3; i < text.length && isSpace(text[i]); i++) if (isBreak(text[i])) openingEnds.push(i);
  const first = openingEnds[0];
  if (first === undefined) return undefined;
  const closingFence = `${indent}---`;
  const lastBreakInWhitespace = (from: number): number => {
    let index = -1;
    for (let i = from; i < text.length && isSpace(text[i]); i++) if (isBreak(text[i])) index = i;
    return index;
  };
  const closingEnd = (i: number): number => (isBreak(text[i]) && text.startsWith(closingFence, i + 1) ? lastBreakInWhitespace(i + 1 + closingFence.length) : -1);
  let lastClosingFence = -1;
  for (let i = first + 1; i < text.length; i++) if (closingEnd(i) !== -1) lastClosingFence = i;
  if (lastClosingFence === -1) return undefined;
  let openingEnd = first;
  for (const candidate of openingEnds) if (candidate < lastClosingFence) openingEnd = candidate;
  const bodyStart = openingEnd + 1;
  for (let i = bodyStart; i <= lastClosingFence; i++) {
    const end = closingEnd(i);
    if (end !== -1) return { indent, body: text.slice(bodyStart, i), length: end + 1 };
  }

  return undefined;
}

/** The lines Mermaid 13 steps over to find the front matter: blank ones, `%%` comments and directives of one line. */
const BEFORE_FRONT_MATTER = /^(?:[^\S\n]*(?:%%(?!\{)[^\n]*|%%\{[^\n]*\}%%[^\S\n]*)?\n)+/;

function lengthBeforeFrontMatter(text: string): number {
  return BEFORE_FRONT_MATTER.exec(text)?.[0].length ?? 0;
}

function lineBreaks(text: string): number {
  let n = 0;
  for (const c of text) if (c === '\n') n++;
  return n;
}

/**
 * Takes the document's configuration out of a diagram's source (ADR 0292): the front matter keeps only `title` and
 * `displayMode`, every `%%{...}%%` directive is removed, and `init`/`initialize` arguments, front matter `config` and
 * `%%{wrap}%%` are filtered into {@link PreparedMermaidSource.config}. Throws {@link MermaidSourceError} for a source
 * longer than {@link MAX_MERMAID_SOURCE} or front matter that is not valid YAML.
 */
export function prepareMermaidSource(source: string): PreparedMermaidSource {
  if (source.length > MAX_MERMAID_SOURCE) {
    throw new MermaidSourceError(`The diagram is longer than ${String(MAX_MERMAID_SOURCE)} characters.`);
  }

  let text = source.replace(/^\uFEFF/, '').replace(/\r\n?/g, '\n');
  let raw: Record<string, unknown> = {};
  let head = '';
  const before = text.slice(0, lengthBeforeFrontMatter(text));
  const front = matchFrontMatter(text.slice(before.length));
  if (front !== undefined) {
    const body = front.indent.length > 0 ? front.body.split('\n').map((l) => (l.startsWith(front.indent) ? l.slice(front.indent.length) : l)).join('\n') : front.body;
    let parsed: unknown;
    try {
      parsed = parseYaml(body, { schema: 'core', maxAliasCount: 0, resolveKnownTags: false }) as unknown;
    } catch (e) {
      throw new MermaidSourceError(`The diagram's front matter is not valid YAML: ${e instanceof Error ? e.message : String(e)}`);
    }

    const meta = isRecord(parsed) ? parsed : {};
    const kept: Record<string, string> = {};
    for (const key of ['title', 'displayMode'] as const) {
      const value = meta[key];
      if (typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean') kept[key] = String(value).slice(0, 1000);
    }

    if (isRecord(meta['config'])) raw = meta['config'];
    if (typeof kept['displayMode'] === 'string') raw = deepMerge(raw, { gantt: { displayMode: kept['displayMode'] } });
    const original = text.slice(before.length, before.length + front.length);
    head = Object.keys(kept).length > 0 ? `---\n${stringifyYaml(kept, { lineWidth: 0 })}---\n` : '';
    // Keep the line count, so Mermaid's error messages name the lines of the original source.
    const missing = lineBreaks(original) - lineBreaks(head);
    if (missing > 0) head += '\n'.repeat(missing);
    // The lines before the block go behind it: the diagram's own lines keep their numbers.
    text = before + text.slice(before.length + front.length);
  }

  // Directives: read init and wrap, then remove every match until none is left (removal could join two halves).
  const configs: Record<string, unknown>[] = [raw];
  for (let round = 0; ; round++) {
    const swapped = text.replace(/'/g, '"'); // Mermaid parses directive arguments with ' read as "
    let found = false;
    DIRECTIVE.lastIndex = 0;
    for (let m = DIRECTIVE.exec(swapped); m !== null; m = DIRECTIVE.exec(swapped)) {
      if (m[0].length === 0) {
        DIRECTIVE.lastIndex++;
        continue;
      }

      found = true;
      const type = (m[1] ?? m[2] ?? '').toLowerCase();
      if (type === 'wrap') configs.push({ wrap: true });
      else if ((type === 'init' || type === 'initialize') && m[4] !== undefined) {
        try {
          const args: unknown = JSON.parse(m[4].trim());
          // `config` inside init means the diagram's own section in Mermaid; Folio drops it (the type is unknown here).
          if (isRecord(args)) configs.push(args);
        } catch {
          // Mermaid ignores a directive it cannot parse; so does Folio.
        }
      }
    }

    if (!found) break;
    if (round >= 8) throw new MermaidSourceError('The diagram has directives Folio cannot take apart.');
    // A directive over several lines leaves its line breaks, so error messages name the right line.
    text = text.replace(DIRECTIVE, (m) => '\n'.repeat(lineBreaks(m)));
  }

  // A second block, or one that only a removed directive uncovered, would be read by Mermaid without Folio's filter.
  if (matchFrontMatter(text.slice(lengthBeforeFrontMatter(text))) !== undefined) {
    throw new MermaidSourceError('The diagram has more than one front matter block, or something before it that Folio cannot step over.');
  }

  let merged: Record<string, unknown> = {};
  for (const c of configs) merged = deepMerge(merged, c);
  return { text: head + text, config: filterDocumentConfig(merged) };
}
