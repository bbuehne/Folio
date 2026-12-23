/**
 * Editor language ids the page supports (ADR 0121). The host picks the id from the file extension
 * (`FormatInfo` in Folio.ViewModels) and sends it in `doc.open` / `doc.setOptions`; the page only
 * maps unknown ids to plain text. No Monaco import, so Vitest can check the list.
 */

/** Ids registered from Monaco's bundled Monarch grammars (monaco-editor 0.58.0 `languages/definitions`). */
export const MONACO_LANGUAGE_IDS = [
  'markdown',
  'html',
  'css',
  'javascript',
  'typescript',
  'xml',
  'yaml',
  'python',
  'csharp',
  'ini',
  'sql',
  'shell',
  'powershell',
  'bat',
  'c',
  'cpp',
  'go',
  'java',
  'kotlin',
  'less',
  'lua',
  'php',
  'r',
  'ruby',
  'rust',
  'scss',
  'swift',
] as const;

/** Ids Folio registers with its own Monarch grammars (Monaco ships none for them). */
export const FOLIO_LANGUAGE_IDS = ['latex', 'json', 'toml', 'csv', 'tsv', 'log', 'jsonl', 'ipynb'] as const;

export const PLAIN_TEXT = 'plaintext';

export type SupportedLanguageId =
  | (typeof MONACO_LANGUAGE_IDS)[number]
  | (typeof FOLIO_LANGUAGE_IDS)[number]
  | typeof PLAIN_TEXT;

const SUPPORTED: ReadonlySet<string> = new Set<string>([...MONACO_LANGUAGE_IDS, ...FOLIO_LANGUAGE_IDS, PLAIN_TEXT]);

/**
 * Ids that say more than the editor needs (ADR 0875): the preview tells an SVG drawing from other XML, and an image file has no text at
 * all, so its empty model is plain text on purpose.
 */
const ALIASES: ReadonlyMap<string, SupportedLanguageId> = new Map([
  ['svg', 'xml'],
  ['image', PLAIN_TEXT],
]);

/** The id the editor uses for `languageId`: the id itself if supported, otherwise plain text. */
export function resolveLanguageId(languageId: string): SupportedLanguageId {
  const id = languageId.trim().toLowerCase();
  return ALIASES.get(id) ?? (SUPPORTED.has(id) ? (id as SupportedLanguageId) : PLAIN_TEXT);
}

export function isSupportedLanguageId(languageId: string): boolean {
  return SUPPORTED.has(languageId) || ALIASES.has(languageId);
}
