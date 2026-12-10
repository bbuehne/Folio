/**
 * The Monaco side of the Markdown editing helpers (folio-7aq.15, ADR 0240-0245): Ctrl+B, Ctrl+I, Ctrl+K,
 * "paste a URL over a selection", "paste an image" and the table formatter. The rules themselves are pure
 * functions in `markdown/editing.ts` and `markdown/table.ts`; this file only reads the model, applies a plan
 * as one undoable `executeEdits` and listens for the paste event.
 *
 * Every edit is an ordinary user edit: it lands on Monaco's undo stack between two undo stops, shows up as
 * `origin: "user"` in `doc.changed`, and does nothing in a read-only editor (`executeEdits` refuses).
 */
import type { editor as MonacoEditor, IDisposable } from 'monaco-editor/editor/editor.api';
import {
  type EditPlan,
  type LineSource,
  type SelectionLike,
  imageMarkdown,
  planLink,
  planPasteUrl,
  planToggleEmphasis,
} from '../markdown/editing';
import { planFormatTable } from '../markdown/table';
import type { Monaco } from './monacoSetup';

const SOURCE = 'folio.markdown';
const MARKDOWN = 'markdown';

export interface MarkdownHelperHost {
  /** The id of the document the editor shows, or undefined when none is open. */
  docId(): string | undefined;
  /**
   * Asks the host to save the clipboard image beside the document and returns its path relative to the
   * document (`assets/image-....png`), or undefined when the host refused or failed (it has told the user).
   * Undefined when the page has no bridge: image paste is then left to the browser.
   */
  pasteImage: ((docId: string) => Promise<string | undefined>) | undefined;
}

function linesOf(model: MonacoEditor.ITextModel): LineSource {
  return { lineCount: model.getLineCount(), line: (n) => model.getLineContent(n) };
}

function hasImage(data: DataTransfer): boolean {
  return Array.from(data.items).some((item) => item.kind === 'file' && item.type.startsWith('image/'));
}

export class MarkdownHelpers implements IDisposable {
  readonly #monaco: Monaco;
  readonly #editor: MonacoEditor.IStandaloneCodeEditor;
  readonly #host: MarkdownHelperHost;
  readonly #disposables: IDisposable[] = [];
  readonly #onPaste = (e: ClipboardEvent): void => {
    this.#handlePaste(e);
  };

  /** `container` is the element the editor was created in: the editor has no DOM node of its own until a model is set. */
  constructor(monaco: Monaco, editor: MonacoEditor.IStandaloneCodeEditor, container: HTMLElement, host: MarkdownHelperHost) {
    this.#monaco = monaco;
    this.#editor = editor;
    this.#host = host;
    const { KeyMod, KeyCode } = monaco;
    const inMarkdown = "editorLangId == 'markdown'";
    // Ctrl+B and Ctrl+I are free in the bundled Monaco; Ctrl+K is the prefix of Monaco's chords (Ctrl+K Ctrl+C
    // comment, fold levels, ...). While a Markdown document is open the single-key binding wins and those chords
    // are unreachable there (ADR 0241); other languages keep them. The bindings exist only while the editor is
    // writable, so a read-only document keeps the chords too.
    this.#action('folio.markdown.bold', 'Markdown: Toggle Bold', [KeyMod.CtrlCmd | KeyCode.KeyB], inMarkdown, () => {
      this.toggleBold();
    });
    this.#action('folio.markdown.italic', 'Markdown: Toggle Italic', [KeyMod.CtrlCmd | KeyCode.KeyI], inMarkdown, () => {
      this.toggleItalic();
    });
    this.#action('folio.markdown.link', 'Markdown: Insert Link', [KeyMod.CtrlCmd | KeyCode.KeyK], inMarkdown, () => {
      this.insertLink();
    });
    // Capture phase on the container: runs before Monaco's own paste handler on its input element.
    container.addEventListener('paste', this.#onPaste, { capture: true });
    this.#disposables.push({
      dispose: () => {
        container.removeEventListener('paste', this.#onPaste, { capture: true });
      },
    });
  }

  toggleBold(): boolean {
    return this.#run((src, sel) => planToggleEmphasis(src, sel, 2));
  }

  toggleItalic(): boolean {
    return this.#run((src, sel) => planToggleEmphasis(src, sel, 1));
  }

  insertLink(): boolean {
    return this.#run(planLink);
  }

  /** Formats the table at the caret. Returns false when the caret is not in a table (or the editor is not Markdown). */
  formatTable(): boolean {
    return this.#run((src, sel) => planFormatTable(src, sel));
  }

  dispose(): void {
    for (const d of this.#disposables) d.dispose();
    this.#disposables.length = 0;
  }

  #action(id: string, label: string, keybindings: number[], keybindingContext: string, run: () => void): void {
    this.#disposables.push(
      this.#editor.addAction({
        id,
        label,
        keybindings,
        keybindingContext,
        precondition: '!editorReadonly',
        run,
      }),
    );
  }

  #model(): MonacoEditor.ITextModel | undefined {
    const model = this.#editor.getModel();
    return model !== null && model.getLanguageId() === MARKDOWN ? model : undefined;
  }

  #selections(): SelectionLike[] {
    return (this.#editor.getSelections() ?? []).map((s) => ({
      anchor: { line: s.selectionStartLineNumber, column: s.selectionStartColumn },
      active: { line: s.positionLineNumber, column: s.positionColumn },
    }));
  }

  /** Plans with the current model and selections and applies the plan as one undoable edit. */
  #run(plan: (src: LineSource, selections: SelectionLike[]) => EditPlan | undefined): boolean {
    const model = this.#model();
    if (model === undefined || this.#editor.getOption(this.#monaco.editor.EditorOption.readOnly)) return false;
    const result = plan(linesOf(model), this.#selections());
    if (result === undefined) return false;
    this.#apply(result);
    return true;
  }

  #apply(plan: EditPlan): void {
    const m = this.#monaco;
    const selections = plan.selections.map(
      (s) => new m.Selection(s.anchor.line, s.anchor.column, s.active.line, s.active.column),
    );
    this.#editor.pushUndoStop();
    if (plan.edits.length > 0) {
      this.#editor.executeEdits(
        SOURCE,
        plan.edits.map((e) => ({
          range: new m.Range(e.startLine, e.startColumn, e.endLine, e.endColumn),
          text: e.text,
          forceMoveMarkers: true,
        })),
        selections,
      );
    } else {
      this.#editor.setSelections(selections);
    }

    this.#editor.pushUndoStop();
  }

  #handlePaste(e: ClipboardEvent): void {
    const model = this.#model();
    const data = e.clipboardData;
    if (model === undefined || data === null || this.#editor.getOption(this.#monaco.editor.EditorOption.readOnly)) return;
    const text = data.getData('text/plain');
    if (text === '') {
      if (this.#host.pasteImage !== undefined && hasImage(data)) {
        e.preventDefault();
        e.stopPropagation();
        void this.#pasteImage(model);
      }

      return;
    }

    const plan = planPasteUrl(linesOf(model), this.#selections(), text);
    if (plan === undefined) return;
    e.preventDefault();
    e.stopPropagation();
    this.#apply(plan);
  }

  async #pasteImage(model: MonacoEditor.ITextModel): Promise<void> {
    const docId = this.#host.docId();
    const pasteImage = this.#host.pasteImage;
    if (docId === undefined || pasteImage === undefined) return;
    // The first selection's text becomes the alt text when it is one line.
    const first = this.#editor.getSelection();
    const picked = first !== null && !first.isEmpty() && first.startLineNumber === first.endLineNumber ? model.getValueInRange(first) : '';
    let path: string | undefined;
    try {
      path = await pasteImage(docId);
    } catch (e) {
      console.error('[markdown] pasting the image failed', e);
      return;
    }

    // The user may have switched documents while the host saved the file.
    if (path === undefined || this.#editor.getModel() !== model || this.#host.docId() !== docId) return;
    const markdown = imageMarkdown(picked, path);
    const selections = this.#editor.getSelections() ?? [];
    this.#editor.pushUndoStop();
    this.#editor.executeEdits(
      SOURCE,
      selections.map((s) => ({ range: s, text: markdown, forceMoveMarkers: true })),
    );
    this.#editor.pushUndoStop();
  }
}
