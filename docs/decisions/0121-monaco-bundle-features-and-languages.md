# 0121. Monaco bundle: pinned 0.58.0, selected features, Monarch-only languages, one worker

- **Status:** Accepted (revisit)
- **Date:** 2026-12-09

## Context

The editor page is served from `https://app.folio.invalid` with every other request blocked
(ADR 0090) and must work offline. monaco-editor 0.58.0 (MIT, latest stable on 2026-12-09) ships an
ESM build whose `editor.main` pulls in every feature, about 80 languages, four language-service
workers (TypeScript, JSON, CSS, HTML) and an LSP client. Monaco's ESM guide for Vite says to
implement `MonacoEnvironment.getWorker` with `?worker` imports, not `getWorkerUrl`.

Some features change the document on their own: `unusualLineTerminators` exists to remove
U+2028/U+2029 from the model (default `prompt`), which SPEC 5.3 forbids. Others open links or
need language services Folio does not ship.

## Decision

- `monaco-editor` pinned at exactly 0.58.0 as a runtime dependency. `src/editor/monacoSetup.ts` is
  the only module that chooses what is bundled: `editor/editor.api` plus bracket matching, caret
  operations, clipboard, codicons, comment, context menu, cursor undo, drag and drop, find/replace,
  folding, go to line, hover, indentation, line selection, line operations, multi-cursor,
  read-only message, smart select, tab focus mode, unicode highlighter, word highlighter and word
  operations. Not bundled: unusual line terminators (and the option is `off`), links, the F1 quick
  command palette, suggestions, code actions, inline completions, the LSP client, all
  language-service workers.
- Languages: Monaco's Monarch grammars for markdown, html, css, javascript, typescript, xml, yaml,
  python, csharp, ini, sql, shell and powershell (lazy chunks, same origin). Folio's own Monarch
  grammars (`src/editor/grammars.ts`) for latex, json, toml, and plain ids for csv and tsv. The
  host chooses the id (`FormatInfo`); unknown ids show as plain text. A Vitest test reads
  `FormatInfo.cs` and fails if the host can send an id the page lacks.
- One worker, the generic editor worker, created through `?worker` (`new EditorWorker()`).
- Monaco's LICENSE and ThirdPartyNotices.txt are emitted into `dist/licenses/monaco-editor/` by a
  Vite plugin, so they ship in `web\` with the app.
- Vite's chunk warning limit is raised to 4096 kB: the 3.47 MB editor chunk is read from disk
  through the virtual host, never downloaded.

## Consequences

- Build output (2026-12-09): editor chunk 3,466,760 bytes (883,520 gzip), editor worker 341,280,
  CSS 154,710, codicon.ttf 154,520, 13 grammar chunks 0.7 to 8.8 kB; 18 files, 4,164,589 bytes
  including the two license files. Playwright confirms the worker and font load from the app
  origin and that nothing else is requested.
- No IntelliSense, validation or formatting for JSON/TS/CSS/HTML. Adding a language service later
  means bundling its worker (megabytes) and is a new decision.
- The diff editor is still inside the editor chunk (the standalone API references it); M3 can use
  it without new bundling work.
- A Monaco upgrade must re-run the golden round trip (ADR 0120) and re-check the feature list.

## Alternatives considered

- **`import * from 'monaco-editor'` (editor.main):** larger bundle, workers we do not use, and
  the line-terminator remover.
- **vite-plugin-monaco-editor:** an extra dependency for what three lines of `getWorker` do.
- **Shiki/TextMate grammars for LaTeX:** better highlighting but a second tokenizer stack; Shiki
  arrives in M2 for the preview and can be reconsidered then.

## References

- SPEC 4, 5.3, 5.10; ARCHITECTURE 5.3, 7; ADR 0090, 0120
- Beads folio-7aq.3
- Monaco ESM integration (Vite, `getWorker`): https://github.com/microsoft/monaco-editor/blob/v0.58.0/docs/integrate-esm.md
- `unusualLineTerminators` option: monaco-editor 0.58.0 `monaco.d.ts` (`IEditorOptions`)
