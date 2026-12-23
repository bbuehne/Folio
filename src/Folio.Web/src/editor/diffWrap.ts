/**
 * Word wrap of a diff's left side (folio-d64.5, ADR 0868). Monaco 0.58's diff editor turns wrapping off on the left side while it
 * shows one column (narrow, or not laid out yet) by setting both `wordWrapOverride1` and `wordWrapOverride2` to `off`; back in two
 * columns it restores the first one only (diffEditorEditors.js `_adjustOptionsForLeftHandSide`). The left text then stayed cut off
 * at the middle of the view while the right one wrapped.
 */
import type { editor as MonacoEditor, IDisposable } from 'monaco-editor/editor/editor.api';
import type { Monaco } from './monacoSetup';

/** Lets the left side follow the word wrap setting again each time the diff goes back to two columns. */
export function keepLeftSideWrap(monaco: Monaco, left: MonacoEditor.ICodeEditor): IDisposable {
  const first = monaco.editor.EditorOption.wordWrapOverride1;
  const second = monaco.editor.EditorOption.wordWrapOverride2;
  const restore = (): void => {
    // 'off' on the first one means one column: the left side is hidden then and must not wrap.
    if (left.getOption(first) !== 'off' && left.getOption(second) === 'off') left.updateOptions({ wordWrapOverride2: 'inherit' });
  };
  restore();
  return left.onDidChangeConfiguration((e) => {
    if (e.hasChanged(first) || e.hasChanged(second)) restore();
  });
}
