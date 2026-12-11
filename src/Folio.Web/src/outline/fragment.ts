/**
 * Which heading a link fragment names (folio-dz3, ADR 0284): `other.md#setup` opens `other.md` and reveals its `setup` heading.
 *
 * Uses the Markdown module's own headings and slugs (`parse(text).headings`, github-slugger with duplicate suffixes `intro`,
 * `intro-1`): the same ones that become the preview's heading ids (`user-content-<slug>`), so a link matches exactly what the
 * rendered page and the outline show. There is no second slugger.
 *
 * The fragment arrives decoded by the host (`#caf%C3%A9` is `café`). Matching, in order: the exact slug; the slug of the
 * fragment when it still carries the preview's `user-content-` id prefix; a case-insensitive slug match (authors write `#Setup`
 * for a `## Setup` heading, which GitHub renders as `setup`). The first heading wins when several would match.
 */
import type { HeadingInfo } from '../markdown/outline';

export interface FragmentTarget {
  /** 1-based source line of the heading. */
  readonly line: number;
  /** 1-based column of the heading's first character. */
  readonly column: number;
}

const ID_PREFIX = 'user-content-';

/** The heading of `headings` that `fragment` names, or `undefined`. Pure: no DOM, no parser. */
export function matchFragment(headings: readonly Pick<HeadingInfo, 'slug' | 'position'>[], fragment: string): FragmentTarget | undefined {
  const wanted = fragment.trim();
  if (wanted.length === 0) return undefined;
  const candidates = wanted.startsWith(ID_PREFIX) ? [wanted, wanted.slice(ID_PREFIX.length)] : [wanted];
  const lower = candidates.map((c) => c.toLowerCase());
  const hit =
    headings.find((h) => candidates.includes(h.slug)) ?? headings.find((h) => lower.includes(h.slug.toLowerCase()));
  return hit === undefined ? undefined : { line: hit.position.start.line, column: hit.position.start.column };
}

/** Parses `text` as Markdown (loaded on first use, like the outline's) and finds the heading `fragment` names. */
export async function findFragmentHeading(text: string, fragment: string): Promise<FragmentTarget | undefined> {
  const { parse } = await import('../markdown');
  return matchFragment(parse(text).headings, fragment);
}

/** What {@link revealFragment} drives; the page wires the editor, the preview and the session to it. */
export interface FragmentRevealDeps {
  /** The live text of `docId` when it is the open Markdown document, else `undefined`. */
  readonly textOf: (docId: string) => string | undefined;
  /** The same check after the parse: the document may have been replaced or closed meanwhile. */
  readonly isOpen: (docId: string) => boolean;
  /** Moves the editor (unless hidden) and the preview, as an outline pick does. Returns false when the preview had nothing to scroll yet. */
  readonly goTo: (target: FragmentTarget) => boolean;
  /** Runs `fn` once after the preview's next completed render (it had no rendering to scroll yet). */
  readonly afterNextRender: (fn: () => void) => void;
}

/**
 * `editor.action` `revealFragment:<fragment>` (folio-dz3, ADR 0284): reveals the heading the fragment names in the editor and
 * the preview. Returns whether a heading matched; with no match nothing moves (the document stays where it opened).
 */
export async function revealFragment(docId: string, fragment: string, deps: FragmentRevealDeps): Promise<boolean> {
  const text = deps.textOf(docId);
  if (text === undefined) return false;
  const target = await findFragmentHeading(text, fragment);
  if (target === undefined || !deps.isOpen(docId)) return false;
  if (!deps.goTo(target)) {
    deps.afterNextRender(() => {
      if (deps.isOpen(docId)) deps.goTo(target);
    });
  }

  return true;
}
