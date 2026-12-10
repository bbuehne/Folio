/**
 * Writes a clicked task checkbox back to the source (folio-7aq.12, ADR 0280-0283).
 *
 * The preview reports "the checkbox whose `[` is at offset N, shown unchecked, rendered from version V".
 * This class checks all of that against the live Monaco model and, only if it still holds, replaces the
 * one character between the brackets as one undo step. It is an ordinary user edit (`doc.changed` with
 * `origin: "user"` reaches the host as for typing, so the document turns dirty and nothing is saved).
 * It never edits a read-only editor, never edits a version other than the one the preview showed, and
 * never touches anything but that character.
 */
import type { editor as MonacoEditor } from 'monaco-editor/editor/editor.api';
import { type TaskRefusal, planTaskToggle } from '../markdown/tasks';
import type { Monaco } from './monacoSetup';

export interface TaskToggleRequest {
  readonly docId: string;
  /** The page version the preview was rendered from. */
  readonly version: number;
  /** Offset of the marker's `[` in the model text (UTF-16 units), from `data-task-marker`. */
  readonly offset: number;
  /** Whether the preview showed the item checked. */
  readonly checked: boolean;
}

export type TaskToggleOutcome =
  | { readonly toggled: true; readonly checked: boolean }
  | { readonly toggled: false; readonly reason: 'no-document' | 'read-only' | 'stale-preview' | TaskRefusal };

const SOURCE = 'folio.task';

export class TaskToggler {
  readonly #monaco: Monaco;
  readonly #editor: MonacoEditor.IStandaloneCodeEditor;
  readonly #current: () => { docId: string; version: number } | undefined;

  /** `current` is the editor session's open document and its page version. */
  constructor(monaco: Monaco, editor: MonacoEditor.IStandaloneCodeEditor, current: () => { docId: string; version: number } | undefined) {
    this.#monaco = monaco;
    this.#editor = editor;
    this.#current = current;
  }

  toggle(request: TaskToggleRequest): TaskToggleOutcome {
    const model = this.#editor.getModel();
    const current = this.#current();
    if (model === null || current?.docId !== request.docId) return { toggled: false, reason: 'no-document' };
    if (this.#editor.getOption(this.#monaco.editor.EditorOption.readOnly)) return { toggled: false, reason: 'read-only' };
    if (current.version !== request.version) return { toggled: false, reason: 'stale-preview' };
    const plan = planTaskToggle(model.getValue(), request.offset, request.checked);
    if (!plan.ok) return { toggled: false, reason: plan.reason };

    // `getValue()` and `getPositionAt` use the model's own line breaks, so the offset maps exactly (CRLF counts 2).
    const at = model.getPositionAt(plan.edit.offset);
    const range = new this.#monaco.Range(at.lineNumber, at.column, at.lineNumber, at.column + 1);
    this.#editor.pushUndoStop();
    // No end-cursor state: every cursor and selection stays where it was (Monaco tracks them through the edit).
    const applied = this.#editor.executeEdits(SOURCE, [{ range, text: plan.edit.insert, forceMoveMarkers: false }]);
    this.#editor.pushUndoStop();
    return applied ? { toggled: true, checked: plan.edit.checked } : { toggled: false, reason: 'read-only' };
  }
}
