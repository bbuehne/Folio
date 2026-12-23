/**
 * Monarch grammars for the languages monaco-editor 0.58.0 does not ship as basic languages:
 * LaTeX, JSON (Monaco's JSON support is a worker-based language service Folio does not bundle),
 * TOML, and CSV/TSV (no highlighting, but a real language id for the status bar). ADR 0121.
 *
 * Type-only Monaco import: this module is plain data and runs in Vitest without Monaco.
 */
import type { languages } from 'monaco-editor/editor/editor.api';

export interface FolioGrammar {
  id: string;
  aliases: string[];
  extensions: string[];
  conf: languages.LanguageConfiguration;
  /** Undefined: no tokenizer, the text shows as plain text under its own id. */
  language?: languages.IMonarchLanguage;
}

const bracketPairs: languages.CharacterPair[] = [
  ['{', '}'],
  ['[', ']'],
  ['(', ')'],
];

/**
 * LaTeX: comments, control words and symbols, `\begin{env}`/`\end{env}`, inline and display
 * math (`$`, `$$`, `\(`, `\)`, `\[`, `\]`), verbatim-like environments left untokenized.
 */
export const latexLanguage: languages.IMonarchLanguage = {
  defaultToken: '',
  tokenPostfix: '.latex',
  brackets: [
    { open: '{', close: '}', token: 'delimiter.curly' },
    { open: '[', close: ']', token: 'delimiter.square' },
    { open: '(', close: ')', token: 'delimiter.parenthesis' },
  ],
  tokenizer: {
    root: [
      [/%.*$/, 'comment'],
      [/(\\begin)(\s*)(\{)(verbatim\*?|lstlisting|minted|comment)(\})/, ['keyword', '', 'delimiter.curly', 'tag', { token: 'delimiter.curly', next: '@verbatim' }]],
      [/(\\(?:begin|end))(\s*)(\{)([^}]*)(\})/, ['keyword', '', 'delimiter.curly', 'tag', 'delimiter.curly']],
      [/\\\[/, { token: 'string.math', next: '@displayMathBracket' }],
      [/\\\(/, { token: 'string.math', next: '@inlineMathParen' }],
      [/\$\$/, { token: 'string.math', next: '@displayMathDollar' }],
      [/\$/, { token: 'string.math', next: '@inlineMathDollar' }],
      { include: '@commands' },
      [/[{}[\]()]/, '@brackets'],
      [/[&~^_]/, 'delimiter'],
      [/\d+(\.\d+)?(pt|em|ex|cm|mm|in|bp|pc|sp|mu)?\b/, 'number'],
    ],
    commands: [
      [/\\[a-zA-Z@]+\*?/, 'keyword'],
      [/\\[^a-zA-Z@]/, 'keyword.escape'],
    ],
    verbatim: [
      // Simplification: any verbatim-like \end closes the block.
      [/(\\end)(\s*)(\{)(verbatim\*?|lstlisting|minted|comment)(\})/, ['keyword', '', 'delimiter.curly', 'tag', { token: 'delimiter.curly', next: '@pop' }]],
      [/[^\\]+/, ''],
      [/\\/, ''],
    ],
    inlineMathDollar: [
      [/\$/, { token: 'string.math', next: '@pop' }],
      { include: '@mathBody' },
    ],
    displayMathDollar: [
      [/\$\$/, { token: 'string.math', next: '@pop' }],
      { include: '@mathBody' },
    ],
    inlineMathParen: [
      [/\\\)/, { token: 'string.math', next: '@pop' }],
      { include: '@mathBody' },
    ],
    displayMathBracket: [
      [/\\\]/, { token: 'string.math', next: '@pop' }],
      { include: '@mathBody' },
    ],
    mathBody: [
      [/%.*$/, 'comment'],
      [/\\[a-zA-Z@]+/, 'keyword.math'],
      [/\\[^a-zA-Z@()[\]]/, 'keyword.math'],
      [/[^\\$%]+/, 'string.math'],
      [/./, 'string.math'],
    ],
  },
};

export const latexConf: languages.LanguageConfiguration = {
  comments: { lineComment: '%' },
  brackets: bracketPairs,
  autoClosingPairs: [
    { open: '{', close: '}' },
    { open: '[', close: ']' },
    { open: '(', close: ')' },
  ],
  surroundingPairs: [
    { open: '{', close: '}' },
    { open: '[', close: ']' },
    { open: '(', close: ')' },
    { open: '$', close: '$' },
  ],
};

/** JSON and JSON with comments: keys, strings, numbers, literals, comments, delimiters. */
export const jsonLanguage: languages.IMonarchLanguage = {
  defaultToken: 'invalid',
  tokenPostfix: '.json',
  escapes: /\\(?:["\\/bfnrt]|u[0-9A-Fa-f]{4})/,
  tokenizer: {
    root: [
      { include: '@whitespace' },
      [/"(?=(?:[^"\\]|\\.)*"\s*:)/, { token: 'string.key', next: '@key' }],
      [/"/, { token: 'string.value', next: '@string' }],
      [/-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?/, 'number'],
      [/\b(?:true|false|null)\b/, 'keyword'],
      [/[{}[\]]/, '@brackets'],
      [/[,:]/, 'delimiter'],
    ],
    key: [
      [/[^"\\]+/, 'string.key'],
      [/@escapes/, 'string.escape'],
      [/\\./, 'string.escape.invalid'],
      [/"/, { token: 'string.key', next: '@pop' }],
    ],
    string: [
      [/[^"\\]+/, 'string.value'],
      [/@escapes/, 'string.escape'],
      [/\\./, 'string.escape.invalid'],
      [/"/, { token: 'string.value', next: '@pop' }],
    ],
    whitespace: [
      [/[ \t\r\n]+/, ''],
      [/\/\*/, { token: 'comment', next: '@comment' }],
      [/\/\/.*$/, 'comment'],
    ],
    comment: [
      [/[^*]+/, 'comment'],
      [/\*\//, { token: 'comment', next: '@pop' }],
      [/\*/, 'comment'],
    ],
  },
};

export const jsonConf: languages.LanguageConfiguration = {
  comments: { lineComment: '//', blockComment: ['/*', '*/'] },
  brackets: [
    ['{', '}'],
    ['[', ']'],
  ],
  autoClosingPairs: [
    { open: '{', close: '}', notIn: ['string'] },
    { open: '[', close: ']', notIn: ['string'] },
    { open: '"', close: '"', notIn: ['string'] },
  ],
};

/** TOML 1.0: tables, keys, the four string forms, numbers, booleans, date-times, comments. */
export const tomlLanguage: languages.IMonarchLanguage = {
  defaultToken: '',
  tokenPostfix: '.toml',
  tokenizer: {
    root: [
      [/#.*$/, 'comment'],
      [/^\s*\[\[[^\]]*\]\]/, 'metatag'],
      [/^\s*\[[^\]]*\]/, 'metatag'],
      [/[A-Za-z0-9_-]+(?=\s*(?:\.\s*[A-Za-z0-9_"'-]+\s*)*=)/, 'key'],
      [/"""/, { token: 'string', next: '@multiBasic' }],
      [/'''/, { token: 'string', next: '@multiLiteral' }],
      [/"([^"\\]|\\.)*"/, 'string'],
      [/'[^']*'/, 'string'],
      [/\d{4}-\d{2}-\d{2}(?:[Tt ]\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:[Zz]|[+-]\d{2}:\d{2})?)?/, 'number.date'],
      [/\d{2}:\d{2}:\d{2}(?:\.\d+)?/, 'number.date'],
      [/[+-]?(?:inf|nan)\b/, 'number'],
      [/0x[0-9A-Fa-f_]+|0o[0-7_]+|0b[01_]+/, 'number'],
      [/[+-]?\d[\d_]*(?:\.\d[\d_]*)?(?:[eE][+-]?\d+)?/, 'number'],
      [/\b(?:true|false)\b/, 'keyword'],
      [/[{}[\]]/, '@brackets'],
      [/[=,.]/, 'delimiter'],
    ],
    multiBasic: [
      [/"""/, { token: 'string', next: '@pop' }],
      [/\\./, 'string.escape'],
      [/[^"\\]+/, 'string'],
      [/./, 'string'],
    ],
    multiLiteral: [
      [/'''/, { token: 'string', next: '@pop' }],
      [/[^']+/, 'string'],
      [/./, 'string'],
    ],
  },
};

export const tomlConf: languages.LanguageConfiguration = {
  comments: { lineComment: '#' },
  brackets: [
    ['{', '}'],
    ['[', ']'],
  ],
  autoClosingPairs: [
    { open: '{', close: '}' },
    { open: '[', close: ']' },
    { open: '"', close: '"' },
    { open: "'", close: "'" },
  ],
};

export const FOLIO_GRAMMARS: readonly FolioGrammar[] = [
  { id: 'latex', aliases: ['LaTeX', 'latex', 'tex'], extensions: ['.tex', '.latex', '.sty', '.cls'], conf: latexConf, language: latexLanguage },
  { id: 'json', aliases: ['JSON', 'json'], extensions: ['.json', '.jsonc'], conf: jsonConf, language: jsonLanguage },
  { id: 'toml', aliases: ['TOML', 'toml'], extensions: ['.toml'], conf: tomlConf, language: tomlLanguage },
  { id: 'csv', aliases: ['CSV', 'csv'], extensions: ['.csv'], conf: {} },
  { id: 'tsv', aliases: ['TSV', 'tsv'], extensions: ['.tsv'], conf: {} },
  { id: 'log', aliases: ['Log', 'log'], extensions: ['.log'], conf: {} },
  { id: 'jsonl', aliases: ['JSON Lines', 'jsonl', 'ndjson'], extensions: ['.jsonl', '.ndjson'], conf: jsonConf, language: jsonLanguage },
  { id: 'ipynb', aliases: ['Jupyter Notebook', 'ipynb'], extensions: ['.ipynb'], conf: jsonConf, language: jsonLanguage },
];
