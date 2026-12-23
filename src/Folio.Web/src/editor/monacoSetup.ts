/**
 * The only module that decides which parts of monaco-editor 0.58.0 are bundled (ADR 0121).
 *
 * - Core API (`editor/editor.api`) plus the editor features a raw editor needs. Deliberately left
 *   out: `unusualLineTerminators` (its job is to *remove* U+2028/U+2029 from the model, a silent
 *   edit SPEC 5.3 forbids), `links` (would open URLs), the quick command palette (the app owns
 *   Ctrl+Shift+P, ADR 0025), the code-intelligence features (no language services are bundled),
 *   inline completions, the diff editor (M3) and the LSP client.
 * - Languages: Monarch grammars only, no language-service workers (TypeScript/JSON/CSS/HTML
 *   workers are megabytes and do nothing useful for viewing files agents write).
 * - Workers: only the generic editor worker, bundled by Vite through `?worker` (no CDN, no
 *   `getWorkerUrl`, ARCHITECTURE 7). It serves word-based features and the unicode highlighter.
 */
import * as monaco from 'monaco-editor/editor/editor.api';
import EditorWorker from 'monaco-editor/editor/editor.worker?worker';

import 'monaco-editor/features/bracketMatching/register';
import 'monaco-editor/features/caretOperations/register';
import 'monaco-editor/features/clipboard/register';
import 'monaco-editor/features/codicon/register';
import 'monaco-editor/features/comment/register';
import 'monaco-editor/features/contextmenu/register';
import 'monaco-editor/features/cursorUndo/register';
import 'monaco-editor/features/dnd/register';
import 'monaco-editor/features/find/register';
import 'monaco-editor/features/folding/register';
import 'monaco-editor/features/gotoLine/register';
import 'monaco-editor/features/hover/register';
import 'monaco-editor/features/indentation/register';
import 'monaco-editor/features/lineSelection/register';
import 'monaco-editor/features/linesOperations/register';
import 'monaco-editor/features/multicursor/register';
import 'monaco-editor/features/readOnlyMessage/register';
import 'monaco-editor/features/smartSelect/register';
import 'monaco-editor/features/toggleTabFocusMode/register';
import 'monaco-editor/features/unicodeHighlighter/register';
import 'monaco-editor/features/wordHighlighter/register';
import 'monaco-editor/features/wordOperations/register';
import 'monaco-editor/features/wordPartOperations/register';

// Monarch grammars from Monaco (each loads its tokenizer lazily as a same-origin chunk).
import 'monaco-editor/languages/definitions/bat/register';
import 'monaco-editor/languages/definitions/cpp/register';
import 'monaco-editor/languages/definitions/csharp/register';
import 'monaco-editor/languages/definitions/css/register';
import 'monaco-editor/languages/definitions/go/register';
import 'monaco-editor/languages/definitions/html/register';
import 'monaco-editor/languages/definitions/ini/register';
import 'monaco-editor/languages/definitions/java/register';
import 'monaco-editor/languages/definitions/javascript/register';
import 'monaco-editor/languages/definitions/kotlin/register';
import 'monaco-editor/languages/definitions/less/register';
import 'monaco-editor/languages/definitions/lua/register';
import 'monaco-editor/languages/definitions/markdown/register';
import 'monaco-editor/languages/definitions/php/register';
import 'monaco-editor/languages/definitions/powershell/register';
import 'monaco-editor/languages/definitions/python/register';
import 'monaco-editor/languages/definitions/r/register';
import 'monaco-editor/languages/definitions/ruby/register';
import 'monaco-editor/languages/definitions/rust/register';
import 'monaco-editor/languages/definitions/scss/register';
import 'monaco-editor/languages/definitions/shell/register';
import 'monaco-editor/languages/definitions/sql/register';
import 'monaco-editor/languages/definitions/swift/register';
import 'monaco-editor/languages/definitions/typescript/register';
import 'monaco-editor/languages/definitions/xml/register';
import 'monaco-editor/languages/definitions/yaml/register';

import { FOLIO_GRAMMARS } from './grammars';

let initialized = false;

/** Installs the worker factory and Folio's own languages. Idempotent. */
export function initMonaco(): typeof monaco {
  if (initialized) return monaco;
  initialized = true;
  self.MonacoEnvironment = {
    getWorker: () => new EditorWorker(),
  };

  for (const grammar of FOLIO_GRAMMARS) {
    monaco.languages.register({ id: grammar.id, aliases: grammar.aliases, extensions: grammar.extensions });
    monaco.languages.setLanguageConfiguration(grammar.id, grammar.conf);
    if (grammar.language !== undefined) monaco.languages.setMonarchTokensProvider(grammar.id, grammar.language);
  }

  return monaco;
}

export type Monaco = typeof monaco;
