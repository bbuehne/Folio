import { describe, expect, it } from 'vitest';
import { MAX_STYLE_LENGTH, sanitizeStyle } from '../../../src/render/styleFilter';

describe('sanitizeStyle (ADR 0231)', () => {
  it.each([
    ['color:red', 'color: red'],
    ['color: #0a7d2c; font-weight: bold', 'color: #0a7d2c; font-weight: bold'],
    ['COLOR: Red', 'color: Red'],
    ['background: linear-gradient(to right, rgb(1 2 3), hsl(10 20% 30%))', 'background: linear-gradient(to right, rgb(1 2 3), hsl(10 20% 30%))'],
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
});
