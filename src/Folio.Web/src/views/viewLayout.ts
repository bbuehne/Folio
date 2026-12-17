/**
 * Page layout for the three view modes of a tab (SPEC 5.2, ADR 0170, folio-7aq.13).
 *
 * The page has two panes inside one host element: the editor pane (Monaco) and the preview pane.
 * `raw` shows the editor only, `rendered` the preview only, `split` both side by side with a
 * splitter between them. The host owns the mode (Core persists it in the session) and tells the
 * page with `view.setMode`; this module only lays the page out. Nothing here renders Markdown:
 * the preview pane is an empty seam (`#folio-preview`, `data-folio-preview-root`) that the
 * Markdown pipeline and live preview fill (folio-7aq.4, folio-7aq.14).
 *
 * The editor pane is hidden with the `hidden` attribute, never removed, so the Monaco instance and
 * its model survive every mode change (its `automaticLayout` re-measures when the pane is shown).
 */
import type { ViewMode } from '../bridge/protocol';

export const SPLIT_MIN = 0.15;
export const SPLIT_MAX = 0.85;
export const SPLIT_DEFAULT = 0.5;
/** Fraction of the host width one arrow key press moves the splitter. */
export const SPLIT_KEY_STEP = 0.02;

/** Clamps a splitter position (the editor pane's share of the width) to the allowed range. */
export function clampSplit(ratio: number): number {
  if (!Number.isFinite(ratio)) return SPLIT_DEFAULT;
  return Math.round(Math.min(SPLIT_MAX, Math.max(SPLIT_MIN, ratio)) * 1000) / 1000;
}

export interface ViewLayout {
  /** Where Monaco is created. */
  readonly editorPane: HTMLElement;
  /** The empty preview seam; the Markdown preview renders into it (folio-7aq.14). */
  readonly previewPane: HTMLElement;
  readonly splitter: HTMLElement;
  /** The diff view's seam (folio-e33.6, ADR 0351): shown instead of the editor and preview panes while a diff is open. */
  readonly diffPane: HTMLElement;
  /** The history view's seam (folio-d64.1.3, ADR 0833): shown instead of every other pane while a version view is open. */
  readonly historyPane: HTMLElement;
  readonly mode: ViewMode;
  /** The editor pane's share of the host width in split mode. */
  readonly splitRatio: number;
  /** True while the diff view is shown. It replaces the panes of every mode; the mode itself is unchanged. */
  readonly diffOpen: boolean;
  /** True while the history (version) view is shown. It covers every other pane, the diff view included, and leaves their state alone. */
  readonly historyOpen: boolean;
  setMode(mode: ViewMode): void;
  /** Shows or hides the diff pane (and hides or restores the editor, splitter and preview). */
  setDiffOpen(open: boolean): void;
  /** Shows or hides the history pane. Only `hidden` flags change: the editor, preview, splitter and diff pane keep everything else. */
  setHistoryOpen(open: boolean): void;
  setSplitRatio(ratio: number): void;
  dispose(): void;
}

/**
 * Builds the panes inside `host` (which must be empty) and returns the controller. The host gets
 * `data-folio-view-mode` so tests and Folio.Snap can read the mode from the DOM.
 */
export function createViewLayout(host: HTMLElement, initial: ViewMode = 'raw'): ViewLayout {
  const doc = host.ownerDocument;
  host.classList.add('folio-views');

  const editorPane = doc.createElement('div');
  editorPane.id = 'folio-editor';
  editorPane.className = 'folio-pane folio-pane-editor';

  const splitter = doc.createElement('div');
  splitter.id = 'folio-splitter';
  splitter.className = 'folio-splitter';
  splitter.setAttribute('role', 'separator');
  splitter.setAttribute('aria-orientation', 'vertical');
  splitter.setAttribute('aria-label', 'Resize editor and preview');
  splitter.tabIndex = 0;

  const previewPane = doc.createElement('div');
  previewPane.id = 'folio-preview';
  previewPane.className = 'folio-pane folio-pane-preview';
  previewPane.dataset['folioPreviewRoot'] = '';
  previewPane.setAttribute('role', 'region');
  previewPane.setAttribute('aria-label', 'Preview');
  // A tab stop, so the keyboard can scroll a preview that has nothing else to focus (axe scrollable-region-focusable, ADR 0815).
  previewPane.tabIndex = 0;

  const diffPane = doc.createElement('div');
  diffPane.id = 'folio-diff';
  diffPane.className = 'folio-pane folio-pane-diff';
  diffPane.hidden = true;

  const historyPane = doc.createElement('div');
  historyPane.id = 'folio-history';
  historyPane.className = 'folio-pane folio-pane-history';
  historyPane.hidden = true;

  host.append(editorPane, splitter, previewPane, diffPane, historyPane);

  let mode: ViewMode = initial;
  let ratio = SPLIT_DEFAULT;
  let diffOpen = false;
  let historyOpen = false;

  const apply = (): void => {
    host.dataset['folioViewMode'] = mode;
    // The history view only hides the other panes (like the diff view): their state, models and scroll stay as they were.
    editorPane.hidden = historyOpen || diffOpen || mode === 'rendered';
    previewPane.hidden = historyOpen || diffOpen || mode === 'raw';
    splitter.hidden = historyOpen || diffOpen || mode !== 'split';
    diffPane.hidden = historyOpen || !diffOpen;
    historyPane.hidden = !historyOpen;
    if (historyOpen) host.dataset['folioHistory'] = 'open';
    else delete host.dataset['folioHistory'];
    if (diffOpen) host.dataset['folioDiff'] = 'open';
    else delete host.dataset['folioDiff'];
    const editorShare = mode === 'split' ? ratio : 1;
    editorPane.style.flex = mode === 'split' ? `0 0 ${String(editorShare * 100)}%` : '1 1 auto';
    previewPane.style.flex = '1 1 0';
    splitter.setAttribute('aria-valuenow', String(Math.round(ratio * 100)));
    splitter.setAttribute('aria-valuemin', String(Math.round(SPLIT_MIN * 100)));
    splitter.setAttribute('aria-valuemax', String(Math.round(SPLIT_MAX * 100)));
  };

  const setRatio = (next: number): void => {
    ratio = clampSplit(next);
    apply();
  };

  const onPointerDown = (e: PointerEvent): void => {
    if (e.button !== 0) return;
    e.preventDefault();
    splitter.setPointerCapture(e.pointerId);
    host.classList.add('folio-splitting');
  };
  const onPointerMove = (e: PointerEvent): void => {
    if (!splitter.hasPointerCapture(e.pointerId)) return;
    const box = host.getBoundingClientRect();
    if (box.width <= 0) return;
    setRatio((e.clientX - box.left) / box.width);
  };
  const onPointerUp = (e: PointerEvent): void => {
    if (splitter.hasPointerCapture(e.pointerId)) splitter.releasePointerCapture(e.pointerId);
    host.classList.remove('folio-splitting');
  };
  const onKeyDown = (e: KeyboardEvent): void => {
    if (e.ctrlKey || e.altKey || e.metaKey) return;
    const delta = e.key === 'ArrowLeft' ? -SPLIT_KEY_STEP : e.key === 'ArrowRight' ? SPLIT_KEY_STEP : 0;
    if (e.key === 'Home') setRatio(SPLIT_MIN);
    else if (e.key === 'End') setRatio(SPLIT_MAX);
    else if (e.key === 'Enter') setRatio(SPLIT_DEFAULT);
    else if (delta !== 0) setRatio(ratio + delta);
    else return;
    e.preventDefault();
    e.stopPropagation();
  };

  splitter.addEventListener('pointerdown', onPointerDown);
  splitter.addEventListener('pointermove', onPointerMove);
  splitter.addEventListener('pointerup', onPointerUp);
  splitter.addEventListener('pointercancel', onPointerUp);
  splitter.addEventListener('keydown', onKeyDown);
  apply();

  return {
    editorPane,
    previewPane,
    splitter,
    diffPane,
    historyPane,
    get historyOpen() {
      return historyOpen;
    },
    get diffOpen() {
      return diffOpen;
    },
    get mode() {
      return mode;
    },
    get splitRatio() {
      return ratio;
    },
    setMode(next) {
      if (next === mode) return;
      mode = next;
      apply();
    },
    setDiffOpen(open) {
      if (open === diffOpen) return;
      diffOpen = open;
      apply();
    },
    setHistoryOpen(open) {
      if (open === historyOpen) return;
      historyOpen = open;
      apply();
    },
    setSplitRatio: setRatio,
    dispose() {
      splitter.removeEventListener('pointerdown', onPointerDown);
      splitter.removeEventListener('pointermove', onPointerMove);
      splitter.removeEventListener('pointerup', onPointerUp);
      splitter.removeEventListener('pointercancel', onPointerUp);
      splitter.removeEventListener('keydown', onKeyDown);
      host.classList.remove('folio-views', 'folio-splitting');
      delete host.dataset['folioViewMode'];
      delete host.dataset['folioDiff'];
      delete host.dataset['folioHistory'];
      historyPane.remove();
      diffPane.remove();
      editorPane.remove();
      splitter.remove();
      previewPane.remove();
    },
  };
}
