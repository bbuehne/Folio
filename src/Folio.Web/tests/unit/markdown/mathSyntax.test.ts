// Inline math dollar rules (ADR 0261): remark-math's construct plus Pandoc's rules for single dollars.
import { describe, expect, it } from 'vitest';
import { parse, serialize } from '../../../src/markdown';
import { findAll, readFixture } from './helpers';

function inline(source: string): string[] {
  return findAll(parse(source).tree, 'inlineMath').map((n) => n.value);
}

describe('inline math dollar rules', () => {
  it.each([
    ['$x$', ['x']],
    ['a $x^2$ b', ['x^2']],
    ['$e^{i\\pi} + 1 = 0$', ['e^{i\\pi} + 1 = 0']],
    ['$\\frac{a}{b}$, then $c$.', ['\\frac{a}{b}', 'c']],
    ['($x$)', ['x']],
    ['$$x$$ inline double', ['x']],
    ['$$ x $$', ['x']],
    ['two lines $a\nb$', ['a\nb']],
  ])('%j is math %j', (source, expected) => {
    expect(inline(source)).toEqual(expected);
  });

  it.each([
    'A price like $5 and $10 is money.',
    '$20,000 and $30,000',
    '$5 and $6',
    'costs $ 5$',
    'x$ y $',
    '$x $',
    '$ x$',
    '$x$5',
    'escaped \\$x$',
    '`$x$` in code',
    'only one $ sign',
    '$',
    '$$',
  ])('%j has no math', (source) => {
    expect(inline(source)).toEqual([]);
  });

  it('a failed opener lets a later dollar open', () => {
    // `$5 and $x$`: the first `$` fails at ` $`, so `$x$` is math.
    expect(inline('$5 and $x$')).toEqual(['x']);
  });

  it('the math fixture: prices stay text, every formula parses', () => {
    const { tree } = parse(readFixture('math.md'));
    expect(findAll(tree, 'inlineMath').map((n) => n.value)).toEqual(['e^{i\\pi} + 1 = 0', '\\frac{a}{b}']);
    expect(findAll(tree, 'math')).toHaveLength(2);
    expect(findAll(tree, 'code').filter((c) => c.lang === 'math')).toHaveLength(2);
  });

  it('display math blocks are unchanged (micromark-extension-math flow)', () => {
    const { tree } = parse('$$\n\\int_0^1 x\\,dx\n$$\n\nText.\n');
    expect(findAll(tree, 'math').map((n) => n.value)).toEqual(['\\int_0^1 x\\,dx']);
  });

  it('serializes inline math with single dollars', () => {
    const { tree } = parse('Inline $a^2$.\n');
    expect(serialize(tree)).toBe('Inline $a^2$.\n');
  });
});
