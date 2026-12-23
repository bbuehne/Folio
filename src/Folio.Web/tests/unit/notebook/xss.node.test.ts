// Hostile notebooks in the render worker's code (folio-d64.9, ADR 0875). The page's own check is in tests/unit/render/xss.test.ts, Edge in
// tests/e2e/sanitize.spec.ts.
import { describe, expect, it } from 'vitest';
import type { ContentPolicy } from '../../../src/bridge/protocol';
import type { LightNode } from '../../../src/render/blocks';
import { isOwnAttribute, NOTEBOOK_XSS_CORPUS } from '../render/xssCorpusNotebook';
import { type CheckedElement, violations } from '../render/xssChecks';
import { all, attr, md, nb, render, whole } from './helpers';

const convert = (n: LightNode): CheckedElement[] =>
  n.t === 'e' ? [{ tag: n.tag, attrs: n.attrs.filter(([name, value]) => !isOwnAttribute(name, value)), children: n.children.flatMap(convert) }] : [];

describe('hostile notebooks in the render worker', () => {
  for (const policy of [{ remoteAllowed: false }, { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: true }] satisfies ContentPolicy[]) {
    describe(policy.remoteAllowed ? 'with a folder and remote content allowed' : 'with nothing allowed', () => {
      it.each(NOTEBOOK_XSS_CORPUS)('$name', async ({ notebook }) => {
        const r = await render(notebook, policy);
        expect([r.error, r.unreadable]).toEqual([undefined, undefined]);
        expect(violations(r.blocks.flatMap((b) => (b.node === undefined ? [] : convert(b.node))), policy)).toEqual([]);
      });
    });
  }

  it('a notebook cannot set the attributes that are Folio’s', async () => {
    const r = await render(nb([md('<div data-folio-nb="note" data-folio-cell="a" data-folio-more="0">x</div>')]));
    expect(all(r.blocks.map((b) => b.node), (e) => attr(e, 'data-folio-nb') !== undefined)).toHaveLength(1); // the cell
    expect(whole(r)).toBe('x');
  });
});
