/**
 * What picking an outline entry does (folio-y2u.2, folio-y2u.7, ADR 0531, 0533). Kept apart from the panel so the rules are
 * unit tested without a DOM or Monaco.
 *
 * - The editor moves its caret to the heading and puts the heading's line at the top of the view, unless the editor is
 *   hidden (Rendered mode), where moving or focusing it would do nothing useful.
 * - The Markdown preview scrolls the heading to the top, unless it is hidden (Raw mode).
 * - An HTML document has no preview in this page: its rendered view is the host's separate, isolated WebView2 (ADR 0400),
 *   which has no bridge. The page asks the host (`view.revealPreview`) to scroll that view to the entry's heading, named by
 *   its position among the document's `h1`-`h6` elements (the outline lists exactly those, in document order). The page of
 *   an HTML tab is always in Raw (ADR 0406), so it cannot tell whether the rendered view is shown: the host decides.
 * - A LaTeX document moves the editor only. Its rendered view is the compiled PDF in the host's own view; PDF navigation needs
 *   SyncTeX (folio-7kw.5) and is not done here.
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
  /** Asks the host to scroll an HTML document's rendered view to its `headingIndex`-th heading (`view.revealPreview`). */
  readonly revealHtmlPreview: (headingIndex: number, line: number) => void;
}

/** Moves the views to `entry`, the `index`-th entry (0-based) of an outline of `kind`. */
export function navigateToEntry(entry: OutlineEntry, index: number, kind: OutlineKind, targets: OutlineNavigation): void {
  const mode = targets.mode();
  if (mode !== 'rendered' || kind !== 'markdown') {
    targets.editor.reveal(entry.line, entry.column);
    targets.editor.scrollToLine(entry.line, 0);
  }

  if (kind === 'markdown' && mode !== 'raw') targets.preview.revealLine(entry.line);
  if (kind === 'html' && Number.isSafeInteger(index) && index >= 0) targets.revealHtmlPreview(index, entry.line);
}
