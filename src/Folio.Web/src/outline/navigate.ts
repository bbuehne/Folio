/**
 * What picking an outline entry does (folio-y2u.2, ADR 0531). Kept apart from the panel so the rules are unit tested
 * without a DOM or Monaco.
 *
 * - The editor moves its caret to the heading and puts the heading's line at the top of the view, unless the editor is
 *   hidden (Rendered mode), where moving or focusing it would do nothing useful.
 * - The Markdown preview scrolls the heading to the top, unless it is hidden (Raw mode).
 * - An HTML document has no preview in this page (its rendered view is the host's separate, isolated WebView2, ADR 0400),
 *   so only the editor moves. The preview of an HTML document needs a host-side scroll request, which does not exist yet
 *   (PROGRESS M5, Beads follow-up).
 */
import type { ViewMode } from '../bridge/protocol';
import type { OutlineEntry, OutlineKind } from './extract';

export interface OutlineEditorTarget {
  reveal(line: number, column: number): void;
  scrollToLine(line: number, offsetPx: number): void;
}

export interface OutlinePreviewTarget {
  revealLine(line: number): boolean;
}

export interface OutlineNavigation {
  /** The tab's current view mode (what the host last set). */
  readonly mode: () => ViewMode;
  readonly editor: OutlineEditorTarget;
  readonly preview: OutlinePreviewTarget;
}

export function navigateToEntry(entry: OutlineEntry, kind: OutlineKind, targets: OutlineNavigation): void {
  const mode = targets.mode();
  if (mode !== 'rendered' || kind === 'html') {
    targets.editor.reveal(entry.line, entry.column);
    targets.editor.scrollToLine(entry.line, 0);
  }

  if (kind === 'markdown' && mode !== 'raw') targets.preview.revealLine(entry.line);
}
