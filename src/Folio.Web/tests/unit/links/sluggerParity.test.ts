/**
 * The link checker's heading slugs (folio-d64.10, ADR 0845) are computed in Folio.Core by a C# copy of github-slugger
 * (src/Folio.Core/Links/HeadingSlugger.cs). This suite keeps the copy honest from the web layer's side: the C# character class
 * must be github-slugger's own regex source, and the shared vectors in tests/link-parity/heading-slugs.json must be what the
 * preview's own parser and slugger produce. Folio.Core.Tests checks the same vectors against the C# scanner.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { regex } from 'github-slugger/regex.js';
import { describe, expect, it } from 'vitest';
import { parse } from '../../../src/markdown';

interface SlugCase {
  readonly name: string;
  readonly markdown: string;
  readonly slugs: readonly string[];
}

const repoRoot = resolve(import.meta.dirname, '../../../../..');
const vectors = JSON.parse(readFileSync(resolve(repoRoot, 'tests/link-parity/heading-slugs.json'), 'utf8')) as { cases: SlugCase[] };

describe('heading slug parity with Folio.Core', () => {
  it.each(vectors.cases.map((c) => [c.name, c] as const))('%s', (_name, c) => {
    expect(parse(c.markdown).headings.map((h) => h.slug)).toEqual(c.slugs);
  });

  it('the C# slugger removes exactly the characters github-slugger removes', () => {
    const source = readFileSync(resolve(repoRoot, 'src/Folio.Core/Links/HeadingSlugger.cs'), 'utf8');
    const match = /private const string RemovedCharacters = @"([^"]*)";/.exec(source);
    expect(match).not.toBeNull();
    expect(match?.[1]).toBe(regex.source);
  });
});
