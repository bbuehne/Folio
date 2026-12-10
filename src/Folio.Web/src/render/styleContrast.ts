/**
 * Readable text on an author-set background (folio-cdg, ADR 0390). DOM-free; used by `styleFilter.ts`.
 *
 * Raw HTML like `<div style="background:#eef">` sets a background but no text colour. The text then inherits the
 * theme's colour, which in the dark theme is light: light text on the author's light background. The author
 * chose a fixed background, so the colour of the text on it cannot depend on the theme either. When a style sets a
 * background and no `color`, {@link readableTextColor} picks the more contrasting of a near-black and white for
 * that background, and the style filter appends it. A `color` the author did set is never touched.
 *
 * Only backgrounds Folio can read are handled: hex, `rgb()`, `hsl()` and the CSS named colours, alone or as the
 * stops of a gradient (the luminance of the stops is averaged). Anything else (`oklch()`, `color-mix()`, a
 * translucent colour with alpha under 0.5, which lets the theme show through) leaves the text colour alone.
 */

const DARK_TEXT = '#1f2328';
const LIGHT_TEXT = '#ffffff';
const DARK_TEXT_LUMINANCE = 0.0162; // relative luminance of #1f2328

const NAMED: Record<string, string> = {
  aliceblue: 'f0f8ff', antiquewhite: 'faebd7', aqua: '00ffff', aquamarine: '7fffd4', azure: 'f0ffff', beige: 'f5f5dc',
  bisque: 'ffe4c4', black: '000000', blanchedalmond: 'ffebcd', blue: '0000ff', blueviolet: '8a2be2', brown: 'a52a2a',
  burlywood: 'deb887', cadetblue: '5f9ea0', chartreuse: '7fff00', chocolate: 'd2691e', coral: 'ff7f50',
  cornflowerblue: '6495ed', cornsilk: 'fff8dc', crimson: 'dc143c', cyan: '00ffff', darkblue: '00008b', darkcyan: '008b8b',
  darkgoldenrod: 'b8860b', darkgray: 'a9a9a9', darkgreen: '006400', darkgrey: 'a9a9a9', darkkhaki: 'bdb76b',
  darkmagenta: '8b008b', darkolivegreen: '556b2f', darkorange: 'ff8c00', darkorchid: '9932cc', darkred: '8b0000',
  darksalmon: 'e9967a', darkseagreen: '8fbc8f', darkslateblue: '483d8b', darkslategray: '2f4f4f', darkslategrey: '2f4f4f',
  darkturquoise: '00ced1', darkviolet: '9400d3', deeppink: 'ff1493', deepskyblue: '00bfff', dimgray: '696969',
  dimgrey: '696969', dodgerblue: '1e90ff', firebrick: 'b22222', floralwhite: 'fffaf0', forestgreen: '228b22',
  fuchsia: 'ff00ff', gainsboro: 'dcdcdc', ghostwhite: 'f8f8ff', gold: 'ffd700', goldenrod: 'daa520', gray: '808080',
  green: '008000', greenyellow: 'adff2f', grey: '808080', honeydew: 'f0fff0', hotpink: 'ff69b4', indianred: 'cd5c5c',
  indigo: '4b0082', ivory: 'fffff0', khaki: 'f0e68c', lavender: 'e6e6fa', lavenderblush: 'fff0f5', lawngreen: '7cfc00',
  lemonchiffon: 'fffacd', lightblue: 'add8e6', lightcoral: 'f08080', lightcyan: 'e0ffff', lightgoldenrodyellow: 'fafad2',
  lightgray: 'd3d3d3', lightgreen: '90ee90', lightgrey: 'd3d3d3', lightpink: 'ffb6c1', lightsalmon: 'ffa07a',
  lightseagreen: '20b2aa', lightskyblue: '87cefa', lightslategray: '778899', lightslategrey: '778899',
  lightsteelblue: 'b0c4de', lightyellow: 'ffffe0', lime: '00ff00', limegreen: '32cd32', linen: 'faf0e6', magenta: 'ff00ff',
  maroon: '800000', mediumaquamarine: '66cdaa', mediumblue: '0000cd', mediumorchid: 'ba55d3', mediumpurple: '9370db',
  mediumseagreen: '3cb371', mediumslateblue: '7b68ee', mediumspringgreen: '00fa9a', mediumturquoise: '48d1cc',
  mediumvioletred: 'c71585', midnightblue: '191970', mintcream: 'f5fffa', mistyrose: 'ffe4e1', moccasin: 'ffe4b5',
  navajowhite: 'ffdead', navy: '000080', oldlace: 'fdf5e6', olive: '808000', olivedrab: '6b8e23', orange: 'ffa500',
  orangered: 'ff4500', orchid: 'da70d6', palegoldenrod: 'eee8aa', palegreen: '98fb98', paleturquoise: 'afeeee',
  palevioletred: 'db7093', papayawhip: 'ffefd5', peachpuff: 'ffdab9', peru: 'cd853f', pink: 'ffc0cb', plum: 'dda0dd',
  powderblue: 'b0e0e6', purple: '800080', rebeccapurple: '663399', red: 'ff0000', rosybrown: 'bc8f8f',
  royalblue: '4169e1', saddlebrown: '8b4513', salmon: 'fa8072', sandybrown: 'f4a460', seagreen: '2e8b57',
  seashell: 'fff5ee', sienna: 'a0522d', silver: 'c0c0c0', skyblue: '87ceeb', slateblue: '6a5acd', slategray: '708090',
  slategrey: '708090', snow: 'fffafa', springgreen: '00ff7f', steelblue: '4682b4', tan: 'd2b48c', teal: '008080',
  thistle: 'd8bfd8', tomato: 'ff6347', turquoise: '40e0d0', violet: 'ee82ee', wheat: 'f5deb3', white: 'ffffff',
  whitesmoke: 'f5f5f5', yellow: 'ffff00', yellowgreen: '9acd32',
};

/** A colour token: `#hex`, `rgb(...)`, `hsl(...)` or a bare word. */
const TOKEN = /#[0-9a-f]{3,8}(?![0-9a-z])|\b(?:rgb|hsl)a?\([^()]*\)|\b[a-z]+\b/gi;
/** Colour functions Folio does not evaluate: a value using one is not guessed at. */
const UNREADABLE_FUNCTION = /\b(?:color-mix|color|oklch|oklab|lab|lch|hwb)\s*\(/i;
const NUMBER = /^([+-]?(?:\d+\.?\d*|\.\d+))(%|deg|turn)?$/i;

interface Rgba {
  readonly r: number;
  readonly g: number;
  readonly b: number;
  readonly a: number;
}

function clamp(n: number, lo: number, hi: number): number {
  return Math.min(hi, Math.max(lo, n));
}

function hex(token: string): Rgba | null {
  const h = token.slice(1);
  if (![3, 4, 6, 8].includes(h.length)) return null;
  const full = h.length <= 4 ? h.split('').map((c) => c + c).join('') : h;
  const n = (i: number): number => Number.parseInt(full.slice(i, i + 2), 16);
  return { r: n(0), g: n(2), b: n(4), a: full.length === 8 ? n(6) / 255 : 1 };
}

/** A number or percentage; a percentage is a fraction of `scale`. Hue units are `deg` and `turn`. */
function component(p: string | undefined, scale: number): number | null {
  if (p === undefined) return null;
  const m = NUMBER.exec(p);
  if (m === null) return null;
  const v = Number.parseFloat(m[1] ?? '');
  const unit = (m[2] ?? '').toLowerCase();
  if (unit === '%') return (v / 100) * scale;
  if (unit === 'turn') return v * 360;
  return v;
}

function functional(token: string): Rgba | null {
  const open = token.indexOf('(');
  const name = token.slice(0, open).toLowerCase();
  const parts = token.slice(open + 1, -1).replace(/[,/]/g, ' ').trim().split(/\s+/);
  if (parts.length < 3 || parts.length > 4) return null;
  const a = parts[3] === undefined ? 1 : component(parts[3], 1);
  if (a === null) return null;
  if (name === 'rgb' || name === 'rgba') {
    const r = component(parts[0], 255);
    const g = component(parts[1], 255);
    const b = component(parts[2], 255);
    return r === null || g === null || b === null ? null : { r: clamp(r, 0, 255), g: clamp(g, 0, 255), b: clamp(b, 0, 255), a: clamp(a, 0, 1) };
  }

  // hsl(h s l): hue in degrees (or turns); saturation and lightness as percentages (0..100) or fractions.
  const h = component(parts[0], 360);
  const s = component(parts[1], 1);
  const l = component(parts[2], 1);
  if (h === null || s === null || l === null) return null;
  const hue = ((h % 360) + 360) % 360;
  const sat = clamp(parts[1]?.endsWith('%') === true ? s : s / 100, 0, 1);
  const light = clamp(parts[2]?.endsWith('%') === true ? l : l / 100, 0, 1);
  const amp = sat * Math.min(light, 1 - light);
  const f = (n: number): number => {
    const k = (n + hue / 30) % 12;
    return (light - amp * Math.max(-1, Math.min(k - 3, 9 - k, 1))) * 255;
  };
  return { r: f(0), g: f(8), b: f(4), a: clamp(a, 0, 1) };
}

function parseToken(token: string): Rgba | null {
  if (token.startsWith('#')) return hex(token);
  if (token.includes('(')) return functional(token);
  const named = NAMED[token.toLowerCase()];
  return named === undefined ? null : hex(`#${named}`);
}

function linear(c: number): number {
  const s = c / 255;
  return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
}

function luminance(c: Rgba): number {
  return 0.2126 * linear(c.r) + 0.7152 * linear(c.g) + 0.0722 * linear(c.b);
}

/** WCAG contrast ratio of two relative luminances. */
function ratio(a: number, b: number): number {
  return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
}

/**
 * The text colour to give an element whose style sets `background-color`, `background` or `background-image` to
 * `value`, or null when the colour of that background cannot be read (see the file comment).
 */
export function readableTextColor(value: string): string | null {
  if (UNREADABLE_FUNCTION.test(value)) return null;
  let sum = 0;
  let count = 0;
  TOKEN.lastIndex = 0;
  for (let m = TOKEN.exec(value); m !== null; m = TOKEN.exec(value)) {
    const c = parseToken(m[0]);
    if (c === null || c.a < 0.5) continue;
    sum += luminance(c);
    count++;
  }

  if (count === 0) return null;
  const lum = sum / count;
  return ratio(lum, DARK_TEXT_LUMINANCE) >= ratio(lum, 1) ? DARK_TEXT : LIGHT_TEXT;
}
