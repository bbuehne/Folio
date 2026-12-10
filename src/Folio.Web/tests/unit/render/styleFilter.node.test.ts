import { describe, expect, it } from 'vitest';
import { MAX_STYLE_LENGTH, sanitizeStyle } from '../../../src/render/styleFilter';

describe('sanitizeStyle (ADR 0231)', () => {
  it.each([
    ['color:red', 'color: red'],
    ['color: #0a7d2c; font-weight: bold', 'color: #0a7d2c; font-weight: bold'],
    ['COLOR: Red', 'color: Red'],
    ['background: linear-gradient(to right, rgb(1 2 3), hsl(10 20% 30%)); color: #eee', 'background: linear-gradient(to right, rgb(1 2 3), hsl(10 20% 30%)); color: #eee'],
    ['width: calc(100% - 2em); max-width: min(40em, 100%)', 'width: calc(100% - 2em); max-width: min(40em, 100%)'],
    ["font-family: 'Segoe UI', sans-serif", "font-family: 'Segoe UI', sans-serif"],
    ['color: red;;', 'color: red'],
    ['color: red !important', 'color: red !important'],
  ])('keeps %s', (input, expected) => {
    expect(sanitizeStyle(input)).toBe(expected);
  });

  it.each([
    'background: url(https://evil.test/a.png)',
    'background: URL(https://evil.test/a.png)',
    'background-image: url (x)',
    "background-image: image-set('a.png' 1x)",
    "background-image: -webkit-image-set('a.png' 1x)",
    'width: expression(alert(1))',
    'color: var(--folio-md-fg)',
    'content: attr(title)',
    'background: cross-fade(url(a), url(b))',
    'background: element(#x)',
    'background: paint(x)',
    'position: fixed',
    'position: absolute; top: 0',
    'z-index: 9999',
    'transform: translateY(-100px)',
    'translate: 10px',
    'filter: blur(2px)',
    'clip-path: inset(0)',
    'box-shadow: 0 0 0 9999px red',
    'outline: 9999px solid red',
    'animation: x 1s',
    'cursor: none',
    '--x: 1',
    'behavior: url(x.htc)',
    '-moz-binding: url(x)',
    'unknown-thing: 1',
  ])('drops %s', (input) => {
    expect(sanitizeStyle(input)).toBeNull();
  });

  it.each([
    'color: red; background: u\\72l(x)',
    'color: red; /* */ background: url(x)',
    'color: red; @import "x"',
    'color: red} body {background: red',
    'color: red</style><script>',
    'color: re\u0000d',
    "color: 'unterminated",
    'width: calc(1px',
  ])('refuses the whole style for %s', (input) => {
    expect(sanitizeStyle(input)).toBeNull();
  });

  it('keeps the allowed declarations when another is dropped', () => {
    expect(sanitizeStyle('color: red; position: fixed; padding: 4px')).toBe('color: red; padding: 4px');
  });

  it('refuses a style longer than the limit', () => {
    expect(sanitizeStyle(`color: red; ${'padding: 1px; '.repeat(MAX_STYLE_LENGTH / 10)}`)).toBeNull();
  });

  it('reads function names inside quotes too (conservative), and refuses a url after an allowed function', () => {
    expect(sanitizeStyle("font-family: 'a(b)'")).toBeNull();
    expect(sanitizeStyle("background: rgb(1,2,3) url('x')")).toBeNull();
  });

  describe('readable text on an author background (folio-cdg, ADR 0390)', () => {
    it.each([
      ['background:#eef;padding:8px', 'background: #eef; padding: 8px; color: #1f2328'],
      ['background-color: white', 'background-color: white; color: #1f2328'],
      ['background: #112', 'background: #112; color: #ffffff'],
      ['background: rgb(20 30 60)', 'background: rgb(20 30 60); color: #ffffff'],
      ['background: rgb(250, 240, 200)', 'background: rgb(250, 240, 200); color: #1f2328'],
      ['background: hsl(220 60% 15%)', 'background: hsl(220 60% 15%); color: #ffffff'],
      ['background: hsl(50deg 90% 85%)', 'background: hsl(50deg 90% 85%); color: #1f2328'],
      ['background: navy', 'background: navy; color: #ffffff'],
      ['background: linear-gradient(to right, #fff, #ffd)', 'background: linear-gradient(to right, #fff, #ffd); color: #1f2328'],
      ['background-image: linear-gradient(black, #123)', 'background-image: linear-gradient(black, #123); color: #ffffff'],
      ['padding: 4px; background: #eef', 'padding: 4px; background: #eef; color: #1f2328'],
    ])('adds a contrasting colour: %s', (input, expected) => {
      expect(sanitizeStyle(input)).toBe(expected);
    });

    it.each([
      'background: #eef; color: red',
      'color: #fff; background: #eef',
      'background: #112; color: #111',
      'background: #eef; COLOR: blue',
    ])('keeps the author colour: %s', (input) => {
      const out = sanitizeStyle(input);
      expect(out?.match(/color:/g)?.length).toBe(1);
      expect(out?.toLowerCase()).toBe(input.toLowerCase().replace(/;\s*/g, '; ').replace(/:\s*/g, ': '));
    });

    it.each([
      'background: transparent',
      'background: rgb(0 0 0 / 20%)',
      'background: #0000',
      'background: oklch(20% 0.1 200)',
      'background: color-mix(in srgb, red, blue)',
      'background: inherit',
      'padding: 4px',
    ])('leaves the text colour alone when the background is not readable or is translucent: %s', (input) => {
      expect(sanitizeStyle(input)).not.toMatch(/(?:^|; )color:/);
    });

    it('is idempotent (the worker and the page both filter)', () => {
      const once = sanitizeStyle('background:#eef;padding:8px');
      expect(once).not.toBeNull();
      expect(sanitizeStyle(once ?? '')).toBe(once);
    });

    it('picks readable text for a spread of backgrounds (contrast of at least 3.9:1; a mid grey cannot reach more than about 4)', () => {
      const lum = (hex: string): number => {
        const c = [1, 3, 5].map((i) => Number.parseInt(hex.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
        return 0.2126 * (c[0] ?? 0) + 0.7152 * (c[1] ?? 0) + 0.0722 * (c[2] ?? 0);
      };
      for (const bg of ['#ffffff', '#eeeeff', '#ffe08a', '#7a7a7a', '#808080', '#2d6cdf', '#c0392b', '#1e1e1e', '#000000', '#ffff00', '#00aa44']) {
        const out = sanitizeStyle(`background: ${bg}`) ?? '';
        const text = /color: (#[0-9a-f]{6})$/.exec(out)?.[1] ?? '';
        const [a, b] = [lum(bg), lum(text)];
        expect((Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05), `${bg} -> ${text}`).toBeGreaterThanOrEqual(3.9);
      }
    });
  });
});
