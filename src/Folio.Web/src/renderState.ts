/**
 * Render-complete signal (docs/ARCHITECTURE.md section 10.1).
 *
 * Playwright and Folio.Snap wait on `data-folio-render-state="complete"` together with the
 * expected `data-folio-render-seq`. This module only sets the attributes; the tracker that
 * counts outstanding async work for a seq is built with the editor (M1) and preview (M2).
 */

export type RenderState = 'pending' | 'complete';

export function setRenderState(root: HTMLElement, state: RenderState, seq: number): void {
  root.dataset['folioRenderSeq'] = String(seq);
  root.dataset['folioRenderState'] = state;
}
