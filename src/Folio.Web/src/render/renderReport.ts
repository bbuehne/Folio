/**
 * The problem list of `render.report` (folio-8mi, ADR 0713): what the shown Markdown preview tells a reader went wrong,
 * read from the DOM the preview already built. Nothing here renders or changes anything.
 *
 * - every inline error box (`.folio-block-error`: math, Mermaid, Vega, map, or a block that timed out), with the block's
 *   kind, the source line of the element (or its nearest positioned ancestor, ADR 0212) and the box's message;
 * - images left out (`img[data-folio-remote-src]`: remote content not allowed; `img[data-folio-blocked-src]`: outside the
 *   document's folder, unsaved document, or a refused scheme, ADR 0233, 0234) and images that did not load;
 * - links the sanitizer refused (`a[data-folio-blocked-href]`).
 */

import { toBridgeAddress } from '../bridge/documentAddress';
import type { RenderReportProblem } from '../bridge/protocol';

/** Longest message or source excerpt sent per problem; the host cuts again at the same size. */
export const MAX_PROBLEM_TEXT = 2000;

/** Most problems sent in one report; the rest are counted in `problemsOmitted`. */
export const MAX_PROBLEMS = 200;

export interface ScannedProblems {
  readonly problems: RenderReportProblem[];
  readonly omitted: number;
}

function cut(text: string): string {
  const trimmed = text.replace(/\s+/g, ' ').trim();
  return trimmed.length <= MAX_PROBLEM_TEXT ? trimmed : `${trimmed.slice(0, MAX_PROBLEM_TEXT)}…`;
}

/** The 1-based source line of `el`: its own `data-source-start`, else the nearest positioned ancestor's. */
function lineOf(el: Element): number | undefined {
  const positioned = el.closest('[data-source-start]');
  const value = positioned === null ? Number.NaN : Number(positioned.getAttribute('data-source-start'));
  return Number.isInteger(value) && value >= 1 ? value : undefined;
}

function kindOf(el: Element): string {
  const block = el.closest('[data-folio-block]')?.getAttribute('data-folio-block');
  if (block !== undefined && block !== null && /^[a-z][a-z-]{0,23}$/.test(block)) return block;
  return el.classList.contains('folio-math') ? 'math' : 'block';
}

/** The error box's text without its title and source parts (also those of a nested copy). */
function messageOf(box: Element): string {
  const copy = box.cloneNode(true) as Element;
  for (const part of copy.querySelectorAll('.folio-block-error-title, .folio-block-error-source')) part.remove();
  const message = cut(copy.textContent);
  if (message.length > 0) return message;
  return cut(box.querySelector('.folio-block-error-title')?.textContent ?? 'The block could not be rendered.');
}

function problem(kind: string, line: number | undefined, message: string, source?: string): RenderReportProblem {
  return {
    kind,
    ...(line === undefined ? {} : { line }),
    message,
    ...(source === undefined || source.length === 0 ? {} : { source: cut(source) }),
  };
}

/** True when `img` has finished loading and produced no picture (a missing file, or not an image). */
export type ImageFailed = (img: HTMLImageElement) => boolean;

const defaultImageFailed: ImageFailed = (img) => img.getAttribute('src') !== null && img.complete && img.naturalWidth === 0;

/** Scans `root` (the preview's content element) in document order, then sorts by line (problems without a line last). */
export function scanRenderProblems(root: ParentNode, imageFailed: ImageFailed = defaultImageFailed): ScannedProblems {
  const found: RenderReportProblem[] = [];
  const selector = '.folio-block-error, img, a[data-folio-blocked-href]';
  for (const el of root.querySelectorAll(selector)) {
    if (el.classList.contains('folio-block-error')) {
      // A nested box (a copy inside another) is reported once, by its outermost box.
      if (el.parentElement !== null && el.parentElement.closest('.folio-block-error') !== null) continue;
      const source = el.querySelector('.folio-block-error-source')?.textContent ?? undefined;
      found.push(problem(kindOf(el), lineOf(el), messageOf(el), source));
    } else if (el instanceof HTMLImageElement || el.tagName.toLowerCase() === 'img') {
      const img = el as HTMLImageElement;
      const remote = img.getAttribute('data-folio-remote-src');
      const blocked = img.getAttribute('data-folio-blocked-src');
      if (remote !== null) {
        found.push(problem('image', lineOf(img), 'Remote image left out: remote content is not allowed for this document.', remote));
      } else if (blocked !== null) {
        const why = img.getAttribute('title');
        found.push(problem('image', lineOf(img), cut(why !== null && why.length > 0 ? why : 'Image left out.'), blocked));
      } else if (imageFailed(img)) {
        found.push(problem('image', lineOf(img), 'The image could not be loaded (the file is missing or is not an image).', toBridgeAddress(img.getAttribute('src') ?? '') || undefined));
      }
    } else {
      found.push(
        problem('link', lineOf(el), 'Link refused: Folio follows only web, mail and document links.', el.getAttribute('data-folio-blocked-href') ?? undefined),
      );
    }
  }

  const ordered = found
    .map((p, index) => ({ p, index }))
    .sort((a, b) => (a.p.line ?? Number.MAX_SAFE_INTEGER) - (b.p.line ?? Number.MAX_SAFE_INTEGER) || a.index - b.index)
    .map((x) => x.p);
  return { problems: ordered.slice(0, MAX_PROBLEMS), omitted: Math.max(0, ordered.length - MAX_PROBLEMS) };
}
