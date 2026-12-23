/**
 * The work the render worker does for one request (folio-7aq.14, ADR 0213, 0214; sanitization
 * folio-7aq.5, ADR 0230): Markdown text -> `parse` -> `toHast` (raw HTML kept, no positions yet) ->
 * the sanitizer stage (`sanitize.ts`: raw HTML parsed, allowlist, positions, style and URL policy) ->
 * blocks. Pure and synchronous so Vitest runs it in node; `renderWorker.ts` only wires it to `onmessage`.
 */
import type { Root as HastRoot } from 'hast';
import type { ContentPolicy } from '../bridge/protocol';
import { parse, toHast } from '../markdown';
import { readNotebook } from '../notebook/model';
import { renderNotebook } from '../notebook/render';
import { type AsyncBlockCounts, AsyncBlockStage } from './asyncBlocks';
import { type Block, toBlocks } from './blocks';
import { sanitizePreviewTree, type SanitizeCounts } from './sanitize';
import { NO_CONTENT } from './urlPolicy';

/** Page -> worker. */
export interface RenderRequest {
  /** Render id, increasing per page. The worker answers each id once, in order. */
  readonly id: number;
  readonly text: string;
  /** What `text` is (ADR 0875). Absent: Markdown. */
  readonly format?: 'notebook';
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
  /** The async-block stage (math, code) of this render, cache hits included (ADR 0260). */
  readonly asyncMs?: number;
  /** Time spent waiting for KaTeX or grammars to load (first use only). */
  readonly loadMs?: number;
  /** Remote images left out by the policy; the page offers "Load remote content" when > 0. */
  readonly remoteBlocked: number;
  /**
   * Async blocks the worker rendered as an inline error box (a bad formula), in the whole document,
   * not only in the blocks sent. Added to the page's own errors in `render.completed.blockErrors`.
   */
  readonly blockErrors?: number;
  readonly asyncBlocks?: AsyncBlockCounts;
  /** The text cannot be read as a notebook now, and why (ADR 0875); `blocks` is then empty. */
  readonly unreadable?: string;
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

interface Built {
  readonly hast: HastRoot;
  readonly lineCount: number;
  readonly t0: number;
  readonly parseMs: number;
  readonly hastMs: number;
  readonly remoteBlocked: number;
}

/** A notebook that cannot be read: an answer, not a failure. */
class UnreadableError extends Error {}

export class MarkdownRenderer {
  readonly #history = new Map<number, ReadonlySet<string>>();
  readonly #now: () => number;
  /** Math and code (ADR 0260). Exposed so tests can preload KaTeX and grammars. */
  readonly asyncBlocks: AsyncBlockStage;

  constructor(now: () => number = () => performance.now(), asyncBlocks: AsyncBlockStage = new AsyncBlockStage()) {
    this.#now = now;
    this.asyncBlocks = asyncBlocks;
  }

  /**
   * Renders with what is loaded now: a formula before KaTeX loaded is an error box, code before its
   * grammar loaded is plain. The worker uses {@link renderAsync}, which loads first.
   */
  render(request: RenderRequest): RenderResponse {
    const t0 = this.#now();
    try {
      return this.#finish(request, this.#build(request, t0), 0);
    } catch (e) {
      return this.#failed(request, t0, e);
    }
  }

  /** Renders after loading what the document's async blocks need (KaTeX, grammars), so no block is half done. */
  async renderAsync(request: RenderRequest): Promise<RenderResponse> {
    const t0 = this.#now();
    try {
      const built = this.#build(request, t0);
      const loading = this.asyncBlocks.prepare(built.hast);
      let loadMs = 0;
      if (loading !== null) {
        const before = this.#now();
        await loading;
        loadMs = this.#now() - before;
      }

      return this.#finish(request, built, loadMs);
    } catch (e) {
      return this.#failed(request, t0, e);
    }
  }

  #build(request: RenderRequest, t0: number): Built {
    const lineCount = countLines(request.text);
    if (request.format === 'notebook') return this.#buildNotebook(request, lineCount, t0);
    const { tree } = parse(request.text);
    const t1 = this.#now();
    const counts: SanitizeCounts = { remoteBlocked: 0, remoteLoaded: 0 };
    const hast = sanitizePreviewTree(toHast(tree, { rawHtml: 'keep', sourcePositions: false }), request.text, request.policy ?? NO_CONTENT, counts);
    return { hast, lineCount, t0, parseMs: t1 - t0, hastMs: this.#now() - t1, remoteBlocked: counts.remoteBlocked };
  }

  #buildNotebook(request: RenderRequest, lineCount: number, t0: number): Built {
    const notebook = readNotebook(request.text);
    const t1 = this.#now();
    if ('reason' in notebook) throw new UnreadableError(notebook.reason);
    const counts: SanitizeCounts = { remoteBlocked: 0, remoteLoaded: 0 };
    const hast = renderNotebook(notebook, request.policy ?? NO_CONTENT, counts);
    return { hast, lineCount, t0, parseMs: t1 - t0, hastMs: this.#now() - t1, remoteBlocked: counts.remoteBlocked };
  }

  #finish(request: RenderRequest, built: Built, loadMs: number): RenderResponse {
    const t2 = this.#now();
    const asyncCounts = this.asyncBlocks.apply(built.hast);
    const t3 = this.#now();
    const known = request.baseId === null ? undefined : this.#history.get(request.baseId);
    const blocks = toBlocks(built.hast, known);
    const t4 = this.#now();
    this.#remember(request.id, blocks);
    return {
      id: request.id,
      blocks,
      lineCount: built.lineCount,
      parseMs: built.parseMs,
      hastMs: built.hastMs,
      asyncMs: t3 - t2,
      loadMs,
      blocksMs: t4 - t3,
      remoteBlocked: built.remoteBlocked,
      blockErrors: asyncCounts.errors,
      asyncBlocks: asyncCounts,
    };
  }

  #failed(request: RenderRequest, t0: number, e: unknown): RenderResponse {
    this.#history.delete(request.id);
    return {
      id: request.id,
      blocks: [],
      lineCount: countLines(request.text),
      parseMs: this.#now() - t0,
      hastMs: 0,
      blocksMs: 0,
      remoteBlocked: 0,
      ...(e instanceof UnreadableError ? { unreadable: e.message } : { error: e instanceof Error ? e.message : String(e) }),
    };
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
