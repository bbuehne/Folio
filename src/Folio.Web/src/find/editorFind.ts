/**
 * Monaco's find and replace widget driven by the host's find commands (folio-6ov, ADR 0824). Monaco 0.58.0's own actions
 * (contrib/find/browser/findController.js, FIND_IDS in findModel.js) do the work, so the widget, its options (case, whole word,
 * regex, preserve case), its history and its undoable replace are Monaco's: a replace is an ordinary model edit, so it reaches
 * the host as `doc.changed`, Ctrl+Z undoes it and Save writes it with the document's encoding, BOM and line endings.
 */
import type { editor as MonacoEditor } from 'monaco-editor/editor/editor.api';
import type { EditorFindTarget } from './findCommands';

/** Monaco's action ids (FIND_IDS in monaco-editor 0.58.0 contrib/find/browser/findModel.js). */
export const MONACO_FIND_IDS = {
  startFind: 'actions.find',
  startFindWithArgs: 'editor.actions.findWithArgs',
  startFindReplace: 'editor.action.startFindReplaceAction',
  nextMatch: 'editor.action.nextMatchFindAction',
  previousMatch: 'editor.action.previousMatchFindAction',
} as const;

/** The find controller contribution id (`CommonFindController.ID`). */
const FIND_CONTROLLER_ID = 'editor.contrib.findController';

/** The part of the find controller's state read here (`FindReplaceState`). */
interface FindStateLike {
  readonly searchString: string;
  readonly replaceString: string;
}

interface FindControllerLike {
  getState(): FindStateLike;
}

/** Drives the find widget of the editor `current()` returns: the diff view's right side while it is open, else the editor. */
export function createEditorFind(current: () => MonacoEditor.ICodeEditor): EditorFindTarget {
  const trigger = (id: string, args?: unknown): void => {
    current().trigger('folio', id, args);
  };
  const state = (): FindStateLike | undefined =>
    current().getContribution<MonacoEditor.IEditorContribution & FindControllerLike>(FIND_CONTROLLER_ID)?.getState();

  return {
    find(query) {
      // Without a query Monaco seeds the widget from the selection, as its own Ctrl+F does. With one, the first match at or
      // after the caret is selected, as typing it into the widget would.
      if (query === undefined) {
        trigger(MONACO_FIND_IDS.startFind);
        return;
      }

      trigger(MONACO_FIND_IDS.startFindWithArgs, { searchString: query });
      trigger(MONACO_FIND_IDS.nextMatch);
    },
    step(forward, query) {
      if (query !== undefined) trigger(MONACO_FIND_IDS.startFindWithArgs, { searchString: query });
      trigger(forward ? MONACO_FIND_IDS.nextMatch : MONACO_FIND_IDS.previousMatch);
    },
    replace(query) {
      if (query === undefined) {
        trigger(MONACO_FIND_IDS.startFindReplace);
        return;
      }

      // findWithArgs reveals the replace input when a replace string is given; keep the one already typed.
      trigger(MONACO_FIND_IDS.startFindWithArgs, { searchString: query, replaceString: state()?.replaceString ?? '' });
    },
  };
}
