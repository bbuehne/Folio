/**
 * Render-complete signal (docs/ARCHITECTURE.md section 10.1).
 *
 * Playwright and Folio.Snap wait on `data-folio-render-state="complete"` together with the
 * expected `data-folio-render-seq`. `setRenderState` only sets the attributes; `PageRenderTracker`
 * decides them from the editor (M1) and the live preview (M2, ADR 0215).
 */

export type RenderState = 'pending' | 'complete';

export function setRenderState(root: HTMLElement, state: RenderState, seq: number): void {
  root.dataset['folioRenderSeq'] = String(seq);
  root.dataset['folioRenderState'] = state;
}

/**
 * The page's render state: `seq` is the editor's `doc.open` number (as in `view.ready`); the state is
 * `complete` only when the editor finished that seq and the preview, if shown, shows the newest
 * version of the document. An edit in Split mode therefore turns the page `pending` (same seq)
 * until the preview has caught up. A superseded seq never reports complete (the session never
 * completes an old seq; the preview reports pending as soon as a new open or edit arrives).
 */
export class PageRenderTracker {
  readonly #apply: (state: RenderState, seq: number) => void;
  #editorState: RenderState = 'pending';
  #seq = 0;
  #previewPending = false;

  constructor(apply: (state: RenderState, seq: number) => void) {
    this.#apply = apply;
  }

  get state(): RenderState {
    return this.#editorState === 'complete' && !this.#previewPending ? 'complete' : 'pending';
  }

  get seq(): number {
    return this.#seq;
  }

  /** From the editor session (or the boot sequence for seq 0). */
  editor(state: RenderState, seq: number): void {
    this.#editorState = state;
    this.#seq = seq;
    this.#publish();
  }

  /** From the live preview. */
  preview(pending: boolean): void {
    if (pending === this.#previewPending) return;
    this.#previewPending = pending;
    this.#publish();
  }

  #publish(): void {
    this.#apply(this.state, this.#seq);
  }
}
