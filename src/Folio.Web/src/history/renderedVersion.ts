/**
 * The rendered view of one version (folio-d64.1.3, ADR 0833): a second `LivePreview` (the class the page's preview uses, with
 * the same render worker code, sanitizer, DOMPurify hooks, URL policy and async blocks) drawing into the history pane. Nothing of
 * the pipeline is copied: this file only feeds it a document that never changes and cannot be edited.
 *
 * A version is shown as its own document (`<docId>#<n>`), so the DOM and the scroll position of the version before are dropped,
 * and the page's live preview is never touched. Task checkboxes stay disabled (no `toggleTask`), links never navigate the page
 * and nothing is handed to the host (no `openLink`), remote content stays blocked.
 */
import type { ContentPolicy } from '../bridge/protocol';
import type { LivePreview } from '../render/preview';

/** What the history view needs from the rendered view. */
export interface RenderedVersionPort {
  /** Draws `text` as a version of `docId`; the previous version's DOM goes. Idempotent for the same call. */
  show(docId: string, languageId: string, text: string): void;
  /** Empties the pane (the view closed). */
  clear(): void;
  /** The app theme changed: diagrams that bake colours in are drawn again. */
  refreshThemedBlocks(): void;
  /** The preview's size threshold (`largeFile.previewThresholdBytes`): a larger version shows the preview's notice, as the preview does. */
  setThresholdBytes(bytes: number | undefined): void;
}

export class RenderedVersion implements RenderedVersionPort {
  readonly #preview: LivePreview;
  readonly #policyOf: (docId: string) => ContentPolicy;
  #seq = 0;

  constructor(preview: LivePreview, policyOf: (docId: string) => ContentPolicy) {
    this.#preview = preview;
    this.#policyOf = policyOf;
    preview.setMode('rendered');
  }

  show(docId: string, languageId: string, text: string): void {
    this.#seq++;
    const versionId = `${docId}#${String(this.#seq)}`;
    this.#preview.setContentPolicy(versionId, this.#policyOf(docId));
    this.#preview.open({ docId: versionId, seq: this.#seq, version: this.#seq, languageId, readOnly: true, getText: () => text });
  }

  clear(): void {
    this.#preview.closed();
  }

  refreshThemedBlocks(): void {
    this.#preview.refreshThemedBlocks();
  }

  setThresholdBytes(bytes: number | undefined): void {
    this.#preview.setThresholdBytes(bytes);
  }
}
