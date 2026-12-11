/**
 * Copy as rich text on the page (folio-u6y.3, ADR 0620 to 0622).
 *
 * The host owns the clipboard write (CF_HTML, RTF and text, with images it resolves itself), so every gesture ends in the
 * host's command `markdown.copyRichText`, which asks the page for the selection with `clipboard.richSelection`:
 *
 * - **Ctrl+C** (and any other `copy`) with a selection in the preview: the browser's own copy is cancelled (it would put
 *   page markup and `folio.invalid` image URLs on the clipboard), the plain text is put there at once so a paste that
 *   follows immediately still has the words, and the page sends `command.invoke`.
 * - **The preview's context menu** (WebView2's own menus are off in app pages): Copy and Select All.
 * - **The command** from the palette or File menu: the host asks directly.
 *
 * A copy whose selection is in the editor, or anywhere but the preview's article, is left alone.
 */
import { BridgeRequestError } from '../bridge/client';
import type { ClipboardRichSelectionResult, ContentPolicy } from '../bridge/protocol';
import { newNonce } from '../export/assemble';
import { cleanSelection } from './clean';
import { extractSelection } from './extract';
import { toPlainText } from './plainText';
import { toRtf } from './rtf';

/** The host command every copy gesture ends in (`CommandIds.MarkdownCopyRichText`). */
export const COPY_RICH_TEXT_COMMAND = 'markdown.copyRichText';

export const EMPTY_SELECTION: ClipboardRichSelectionResult = { empty: true, html: '', text: '', rtf: '', images: [] };

/** Builds the clipboard forms of what `selection` selects inside `article` (empty when nothing there is selected). */
export function richSelection(selection: Selection | null, article: Element, policy: ContentPolicy, nonce: string): ClipboardRichSelectionResult {
  const extracted = extractSelection(selection, article);
  if (extracted === null) return EMPTY_SELECTION;
  const cleaned = cleanSelection(extracted, policy, nonce);
  const text = toPlainText(cleaned.root);
  if (text.trim() === '' && cleaned.images.length === 0) return EMPTY_SELECTION;
  return { empty: false, html: cleaned.root.outerHTML, text, rtf: toRtf(cleaned.root), images: cleaned.images };
}

export interface RichCopyOptions {
  readonly window: Window;
  /** The preview pane (`#folio-preview`); its `article.folio-markdown` holds the rendered document. */
  readonly previewRoot: HTMLElement;
  /** The open document's id, if any. */
  readonly currentDocId: () => string | undefined;
  /** The content policy the preview renders `docId` with. */
  readonly policy: (docId: string) => ContentPolicy;
  /** Runs the host command (`command.invoke`); undefined outside WebView2, where only the plain text is copied. */
  readonly invokeHostCopy?: () => void;
  /** The token nonce (tests pass a fixed one). */
  readonly nonce?: () => string;
}

export class RichCopy {
  readonly #options: RichCopyOptions;
  readonly #menu: PreviewContextMenu;

  constructor(options: RichCopyOptions) {
    this.#options = options;
    this.#menu = new PreviewContextMenu(options.window.document, {
      copy: () => {
        this.#copyFromMenu();
      },
      selectAll: () => {
        this.#selectAll();
      },
      hasSelection: () => options.invokeHostCopy !== undefined && this.#hasSelection(),
    });
    options.window.document.addEventListener('copy', this.#onCopy);
    options.previewRoot.addEventListener('contextmenu', this.#onContextMenu);
  }

  get #article(): Element | null {
    return this.#options.previewRoot.querySelector(':scope > article.folio-markdown');
  }

  /** `clipboard.richSelection`: the selection of the open document's preview. Throws `not_found` for another document. */
  selection(docId: string): ClipboardRichSelectionResult {
    if (this.#options.currentDocId() !== docId) throw new BridgeRequestError({ code: 'not_found', message: `Document '${docId}' is not open in this page.` });
    const article = this.#article;
    if (article === null) return EMPTY_SELECTION;
    return richSelection(this.#options.window.getSelection(), article, this.#options.policy(docId), this.#options.nonce?.() ?? newNonce());
  }

  dispose(): void {
    this.#options.window.document.removeEventListener('copy', this.#onCopy);
    this.#options.previewRoot.removeEventListener('contextmenu', this.#onContextMenu);
    this.#menu.close();
  }

  #hasSelection(): boolean {
    const article = this.#article;
    return article !== null && extractSelection(this.#options.window.getSelection(), article) !== null;
  }

  readonly #onCopy = (event: ClipboardEvent): void => {
    const docId = this.#options.currentDocId();
    const article = this.#article;
    if (docId === undefined || article === null) return;
    const selection = this.#options.window.getSelection();
    // Only a selection whose both ends are in the article: a copy in Monaco (its own textarea) or the outline is not ours.
    if (selection === null || selection.isCollapsed || !article.contains(selection.anchorNode) || !article.contains(selection.focusNode)) return;
    const result = richSelection(selection, article, this.#options.policy(docId), this.#options.nonce?.() ?? newNonce());
    if (result.empty) return;
    event.preventDefault();
    event.clipboardData?.setData('text/plain', result.text);
    this.#options.invokeHostCopy?.();
  };

  readonly #onContextMenu = (event: MouseEvent): void => {
    const article = this.#article;
    if (article === null || !(event.target instanceof Node) || !article.contains(event.target) || this.#options.currentDocId() === undefined) return;
    event.preventDefault();
    // Focus moves to the menu; the selection it acts on is put back when it closes, before any item runs.
    const selection = this.#options.window.getSelection();
    const saved: Range[] = [];
    if (selection !== null) for (let i = 0; i < selection.rangeCount; i++) saved.push(selection.getRangeAt(i).cloneRange());
    this.#menu.open(event.clientX, event.clientY, () => {
      const current = this.#options.window.getSelection();
      if (current === null || saved.length === 0) return;
      current.removeAllRanges();
      for (const range of saved) current.addRange(range);
    });
  };

  #copyFromMenu(): void {
    // Outside WebView2 there is no host to write the clipboard: the item is disabled there (`hasSelection`).
    if (this.#hasSelection()) this.#options.invokeHostCopy?.();
  }

  #selectAll(): void {
    const article = this.#article;
    const selection = this.#options.window.getSelection();
    if (article === null || selection === null) return;
    const range = this.#options.window.document.createRange();
    range.selectNodeContents(article);
    selection.removeAllRanges();
    selection.addRange(range);
  }
}

interface MenuActions {
  copy(): void;
  selectAll(): void;
  hasSelection(): boolean;
}

/**
 * The preview's context menu: Copy (as rich text) and Select All. A small `role=menu` list at the pointer; arrow keys move,
 * Enter or Space runs an item, Escape, a click elsewhere, scrolling or leaving the window closes it. Pressing on it does not
 * move focus away from, or collapse, the selection it acts on.
 */
export class PreviewContextMenu {
  readonly #doc: Document;
  readonly #actions: MenuActions;
  #element: HTMLElement | undefined;
  #onClosed: (() => void) | undefined;

  constructor(doc: Document, actions: MenuActions) {
    this.#doc = doc;
    this.#actions = actions;
  }

  get element(): HTMLElement | undefined {
    return this.#element;
  }

  open(x: number, y: number, onClosed?: () => void): void {
    this.close();
    const doc = this.#doc;
    const menu = doc.createElement('div');
    menu.className = 'folio-context-menu';
    menu.setAttribute('role', 'menu');
    menu.setAttribute('aria-label', 'Preview');
    const items: HTMLButtonElement[] = [];
    const add = (label: string, shortcut: string, enabled: boolean, run: () => void): void => {
      const item = doc.createElement('button');
      item.type = 'button';
      item.className = 'folio-context-menu-item';
      item.setAttribute('role', 'menuitem');
      item.disabled = !enabled;
      const text = doc.createElement('span');
      text.textContent = label;
      const keys = doc.createElement('span');
      keys.className = 'folio-context-menu-shortcut';
      keys.textContent = shortcut;
      item.append(text, keys);
      item.addEventListener('click', () => {
        this.close();
        run();
      });
      items.push(item);
      menu.append(item);
    };

    add('Copy', 'Ctrl+C', this.#actions.hasSelection(), () => {
      this.#actions.copy();
    });
    add('Select All', 'Ctrl+A', true, () => {
      this.#actions.selectAll();
    });

    // Keep the selection: a press on the menu must not start a new one or take focus from the text.
    menu.addEventListener('mousedown', (e) => {
      e.preventDefault();
    });
    menu.addEventListener('keydown', (e) => {
      const enabled = items.filter((i) => !i.disabled);
      const at = enabled.indexOf(doc.activeElement as HTMLButtonElement);
      if (e.key === 'Escape') {
        e.preventDefault();
        this.close();
      } else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
        e.preventDefault();
        const next = enabled[(at + (e.key === 'ArrowDown' ? 1 : enabled.length - 1) + enabled.length) % enabled.length];
        next?.focus();
      }
    });

    menu.style.left = `${String(Math.max(0, x))}px`;
    menu.style.top = `${String(Math.max(0, y))}px`;
    doc.body.append(menu);
    // Keep it inside the window.
    const view = doc.defaultView;
    if (view !== null) {
      const box = menu.getBoundingClientRect();
      if (box.right > view.innerWidth) menu.style.left = `${String(Math.max(0, view.innerWidth - box.width))}px`;
      if (box.bottom > view.innerHeight) menu.style.top = `${String(Math.max(0, view.innerHeight - box.height))}px`;
    }

    this.#element = menu;
    this.#onClosed = onClosed;
    (items.find((i) => !i.disabled) ?? items[0])?.focus({ preventScroll: true });
    doc.addEventListener('mousedown', this.#onOutside, true);
    doc.addEventListener('scroll', this.#onClose, true);
    view?.addEventListener('blur', this.#onClose);
    view?.addEventListener('resize', this.#onClose);
  }

  close(): void {
    const menu = this.#element;
    if (menu === undefined) return;
    this.#element = undefined;
    menu.remove();
    const closed = this.#onClosed;
    this.#onClosed = undefined;
    closed?.();
    this.#doc.removeEventListener('mousedown', this.#onOutside, true);
    this.#doc.removeEventListener('scroll', this.#onClose, true);
    this.#doc.defaultView?.removeEventListener('blur', this.#onClose);
    this.#doc.defaultView?.removeEventListener('resize', this.#onClose);
  }

  readonly #onOutside = (e: MouseEvent): void => {
    if (this.#element !== undefined && e.target instanceof Node && this.#element.contains(e.target)) return;
    this.close();
  };

  readonly #onClose = (): void => {
    this.close();
  };
}
