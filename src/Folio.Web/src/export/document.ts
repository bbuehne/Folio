/**
 * Self-contained HTML export, the file around the content (folio-u6y.2, ADR 0600, 0602).
 *
 * The file carries its own Content Security Policy: nothing may be fetched except `data:` images and fonts, styles only
 * inline, no script at all, no `<base>`, no form posts. It needs none of those, so the policy costs nothing, and it
 * keeps the file at least as safe as the preview when it is opened in any browser, even if a later change let markup
 * through that the preview would not have run.
 */

/** The preview theme the file is written in (ADR 0602: the app's theme at export time). */
export type ExportTheme = 'light' | 'dark' | 'highContrast' | 'highContrastLight';

/**
 * The sheet colour of a themed file when it is printed (folio-eat, ADR 0811). The page margins are outside the root
 * element's box, so `html { background }` (export.css) does not reach them: Chromium paints them with the colour scheme's
 * own canvas (#121212 for a dark scheme), a darker band around the page. `@page { background }` paints the whole sheet.
 * The values are the themes' `--folio-md-bg` (preview.css). The light themes are white already and get no rule, so light
 * printing is exactly as before. `@page` cannot read the page's custom properties or selectors, so the file states it.
 */
const PAGE_BACKGROUND: Readonly<Record<ExportTheme, string | null>> = { light: null, dark: '#1e1e1e', highContrast: '#000000', highContrastLight: null };

/** The `<style>` element that paints the printed sheet for `theme`, or nothing for the light theme. */
export function pageStyle(theme: ExportTheme): string {
  const colour = PAGE_BACKGROUND[theme];
  return colour === null ? '' : `<style>\n@page { background: ${colour}; }\n</style>\n`;
}

/** The file's Content Security Policy. */
export const EXPORT_CSP = "default-src 'none'; img-src data:; font-src data:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'";

/** The OFL notice written into files that embed the KaTeX fonts (ADR 0263, 0602). */
export const KATEX_FONT_NOTICE =
  'This file embeds the KaTeX fonts (KaTeX_*), unmodified, licensed under the SIL Open Font License, Version 1.1 ' +
  '(https://openfontlicense.org), Reserved Font Names KaTeX_*. Copyright (c) 2009-2010, Design Science, Inc.; ' +
  'Copyright (c) 2014-2018 Khan Academy. The copyright and license statement are also in each font (name table).';

export interface ExportDocumentParts {
  /** The document's name, for `<title>`. */
  readonly title: string;
  readonly theme: ExportTheme;
  /** The stylesheet (`css.ts`), already escaped for a `<style>` element. */
  readonly css: string;
  /** The serialized `article.folio-markdown`. */
  readonly content: string;
  /** True when the KaTeX fonts are embedded: adds their license notice. */
  readonly embedsKatexFonts: boolean;
}

/** `text` escaped for an HTML text node or a double-quoted attribute. */
export function escapeHtml(text: string): string {
  return text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
}

/** The whole file. */
export function buildExportDocument(parts: ExportDocumentParts): string {
  const scheme = parts.theme === 'light' || parts.theme === 'highContrastLight' ? 'light' : 'dark';
  const notice = parts.embedsKatexFonts ? `<!-- ${KATEX_FONT_NOTICE} -->\n` : '';
  return (
    '<!DOCTYPE html>\n' +
    `<html data-folio-theme="${parts.theme}">\n` +
    '<head>\n' +
    '<meta charset="utf-8">\n' +
    `<meta http-equiv="Content-Security-Policy" content="${EXPORT_CSP}">\n` +
    '<meta name="referrer" content="no-referrer">\n' +
    '<meta name="viewport" content="width=device-width, initial-scale=1">\n' +
    `<meta name="color-scheme" content="${scheme}">\n` +
    '<meta name="generator" content="Folio">\n' +
    `<title>${escapeHtml(parts.title)}</title>\n` +
    notice +
    `<style>\n${parts.css}\n</style>\n` +
    pageStyle(parts.theme) +
    '</head>\n' +
    `<body class="folio-pane-preview folio-export">\n${parts.content}\n</body>\n` +
    '</html>\n'
  );
}
