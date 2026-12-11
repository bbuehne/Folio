import { describe, expect, it } from 'vitest';
import { parse } from '../../../src/markdown';
import { findFragmentHeading, matchFragment, revealFragment, type FragmentRevealDeps, type FragmentTarget } from '../../../src/outline/fragment';

const doc = ['# Title', '', '## Setup', '', 'text', '', '## Setup', '', '### Café au lait', '', '## Section B', '', '## Section B!', ''].join('\n');

describe('link fragment to heading (folio-dz3, ADR 0284)', () => {
  it('matches the heading whose slug equals the fragment', async () => {
    expect(await findFragmentHeading(doc, 'title')).toEqual({ line: 1, column: 1 });
    expect(await findFragmentHeading(doc, 'setup')).toEqual({ line: 3, column: 1 });
  });

  it('matches duplicate headings by the renderer\'s suffixed slugs (setup, setup-1)', async () => {
    expect(await findFragmentHeading(doc, 'setup-1')).toEqual({ line: 7, column: 1 });
    expect(await findFragmentHeading(doc, 'section-b')).toEqual({ line: 11, column: 1 });
    expect(await findFragmentHeading(doc, 'section-b-1')).toEqual({ line: 13, column: 1 });
  });

  it('uses exactly the slugs the preview ids are built from (no second slugger)', () => {
    // The renderer's heading id is `user-content-` + HeadingInfo.slug from parse().headings; matching those slugs one by one
    // must land on each heading's own line.
    const { headings } = parse(doc);
    for (const h of headings) {
      expect(matchFragment(headings, h.slug)).toEqual({ line: h.position.start.line, column: h.position.start.column });
      expect(matchFragment(headings, `user-content-${h.slug}`)).toEqual({ line: h.position.start.line, column: h.position.start.column });
    }
  });

  it('matches a decoded non-ASCII fragment (#caf%C3%A9-au-lait arrives as café-au-lait)', async () => {
    expect(await findFragmentHeading(doc, 'café-au-lait')).toEqual({ line: 9, column: 1 });
  });

  it('matches case-insensitively when the author wrote #Setup, with the exact slug winning first', async () => {
    expect(await findFragmentHeading(doc, 'Setup')).toEqual({ line: 3, column: 1 });
    expect(await findFragmentHeading(doc, 'SECTION-B-1')).toEqual({ line: 13, column: 1 });
  });

  it('finds nothing for an unknown, empty or blank fragment', async () => {
    expect(await findFragmentHeading(doc, 'nope')).toBeUndefined();
    expect(await findFragmentHeading(doc, '')).toBeUndefined();
    expect(await findFragmentHeading(doc, '   ')).toBeUndefined();
    expect(await findFragmentHeading('no headings here', 'setup')).toBeUndefined();
  });

  it('ignores headings inside code fences and front matter, like the outline', async () => {
    const text = '---\ntitle: x\n---\n\n```md\n# Hidden\n```\n\n# Real\n';
    expect(await findFragmentHeading(text, 'hidden')).toBeUndefined();
    expect(await findFragmentHeading(text, 'real')).toEqual({ line: 9, column: 1 });
  });
});

describe('revealFragment', () => {
  function deps(over: Partial<FragmentRevealDeps> = {}): { deps: FragmentRevealDeps; moved: FragmentTarget[]; waiting: (() => void)[] } {
    const moved: FragmentTarget[] = [];
    const waiting: (() => void)[] = [];
    return {
      moved,
      waiting,
      deps: {
        textOf: (id) => (id === 'd1' ? doc : undefined),
        isOpen: (id) => id === 'd1',
        goTo: (t) => {
          moved.push(t);
          return true;
        },
        afterNextRender: (fn) => waiting.push(fn),
        ...over,
      },
    };
  }

  it('moves the views to the matched heading', async () => {
    const t = deps();
    expect(await revealFragment('d1', 'setup-1', t.deps)).toBe(true);
    expect(t.moved).toEqual([{ line: 7, column: 1 }]);
  });

  it('moves nothing when no heading matches', async () => {
    const t = deps();
    expect(await revealFragment('d1', 'nope', t.deps)).toBe(false);
    expect(t.moved).toEqual([]);
  });

  it('does nothing for a document that is not the open Markdown one', async () => {
    const t = deps();
    expect(await revealFragment('other', 'setup', t.deps)).toBe(false);
    expect(t.moved).toEqual([]);
  });

  it('does nothing when the document was replaced while the headings were read', async () => {
    const t = deps({ isOpen: () => false });
    expect(await revealFragment('d1', 'setup', t.deps)).toBe(false);
    expect(t.moved).toEqual([]);
  });

  it('retries once after the preview\'s next render when it had nothing to scroll yet, and only for the same open document', async () => {
    let rendered = false;
    let open = true;
    const t = deps({
      goTo: (target) => {
        t.moved.push(target);
        return rendered;
      },
      isOpen: () => open,
    });
    expect(await revealFragment('d1', 'setup', t.deps)).toBe(true);
    expect(t.moved).toHaveLength(1);
    expect(t.waiting).toHaveLength(1);
    rendered = true;
    t.waiting[0]?.();
    expect(t.moved).toHaveLength(2);

    // A render after the document was closed does not scroll anything.
    rendered = false;
    expect(await revealFragment('d1', 'setup', t.deps)).toBe(true);
    open = false;
    const before = t.moved.length;
    t.waiting[1]?.();
    expect(t.moved).toHaveLength(before);
  });
});
