/**
 * The work the render worker does for one request (folio-7aq.14, ADR 0213, 0214; sanitization
 * folio-7aq.5, ADR 0230): Markdown text -> `parse` -> `toHast` (raw HTML kept, no positions yet) ->
 * the sanitizer stage (`sanitize.ts`: raw HTML parsed, allowlist, positions, style and URL policy) ->
 * blocks. Pure and synchronous so Vitest runs it in node; `renderWorker.ts` only wires it to `onmessage`.
 */
import type { ContentPolicy } from '../bridge/protocol';
import { parse, toHast } from '../markdown';
import { type Block, toBlocks } from './blocks';
import { sanitizePreviewTree, type SanitizeCounts } from './sanitize';
import { NO_CONTENT } from './urlPolicy';

/** Page -> worker. */
export interface RenderRequest {
  /** Render id, increasing per page. The worker answers each id once, in order. */
  readonly id: number;
  readonly text: string;
  /**
   * The id of the result the page shows now, or null. When the worker still knows that result's
   * block keys, blocks with those keys are sent without their node (the page reuses its own).
   */
  readonly baseId: number | null;
  /** What images may load (ADR 0232 to 0234). Absent: nothing (no folder, no remote content). */
  readonly policy?: ContentPolicy;
}

/** Worker -> page. */
export interface RenderResponse {
  readonly id: number;
  readonly blocks: readonly Block[];
  /** Lines of the text (as Monaco counts them: CRLF, CR and LF each end a line). */
  readonly lineCount: number;
  readonly parseMs: number;
  readonly hastMs: number;
  readonly blocksMs: number;
  /** Remote images left out by the policy; the page offers "Load remote content" when > 0. */
  readonly remoteBlocked: number;
  /** Set when rendering failed; `blocks` is then empty. */
  readonly error?: string;
}

/** Results whose keys are remembered for `baseId`. The page has at most one request in flight. */
const HISTORY = 4;

export function countLines(text: string): number {
  let lines = 1;
  for (let i = 0; i < text.length; i++) {
    const c = text.charCodeAt(i);
    if (c === 10) lines++;
    else if (c === 13) {
      lines++;
      if (text.charCodeAt(i + 1) === 10) i++;
    }
  }

  return lines;
}

export class MarkdownRenderer {
  readonly #history = new Map<number, ReadonlySet<string>>();
  readonly #now: () => number;

  constructor(now: () => number = () => performance.now()) {
    this.#now = now;
  }

  render(request: RenderRequest): RenderResponse {
    const t0 = this.#now();
    const lineCount = countLines(request.text);
    try {
      const { tree } = parse(request.text);
      const t1 = this.#now();
      const counts: SanitizeCounts = { remoteBlocked: 0, remoteLoaded: 0 };
      const hast = sanitizePreviewTree(toHast(tree, { rawHtml: 'keep', sourcePositions: false }), request.text, request.policy ?? NO_CONTENT, counts);
      const t2 = this.#now();
      const known = request.baseId === null ? undefined : this.#history.get(request.baseId);
      const blocks = toBlocks(hast, known);
      const t3 = this.#now();
      this.#remember(request.id, blocks);
      return { id: request.id, blocks, lineCount, parseMs: t1 - t0, hastMs: t2 - t1, blocksMs: t3 - t2, remoteBlocked: counts.remoteBlocked };
    } catch (e) {
      this.#history.delete(request.id);
      return {
        id: request.id,
        blocks: [],
        lineCount,
        parseMs: this.#now() - t0,
        hastMs: 0,
        blocksMs: 0,
        remoteBlocked: 0,
        error: e instanceof Error ? e.message : String(e),
      };
    }
  }

  #remember(id: number, blocks: readonly Block[]): void {
    this.#history.set(id, new Set(blocks.map((b) => b.key)));
    while (this.#history.size > HISTORY) {
      const oldest = this.#history.keys().next().value;
      if (oldest === undefined) break;
      this.#history.delete(oldest);
    }
  }
}
