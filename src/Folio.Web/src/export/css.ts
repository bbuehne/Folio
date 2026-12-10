/**
 * Self-contained HTML export, the stylesheet (folio-u6y.2, ADR 0600, 0602): the preview's own styles, KaTeX's with
 * its fonts as `data:` URLs, and the user's `preview.css`, as one `<style>` text that loads nothing.
 *
 * - Built-in styles must not reference anything but `data:` URLs once the fonts are replaced; one that does is a bug
 *   and fails the export (better than a file that silently tries the network).
 * - The user's stylesheet is the user's own CSS, so it is kept, but `@import` rules are dropped and every `url()` that
 *   is not `data:` becomes `none`: in the preview such a URL was either refused or, for an `https:` image with remote
 *   content allowed, fetched by the host; the file loads nothing (ADR 0602).
 * - `</style` is escaped (`<\/style`, the CSS escape of `/`), so no stylesheet text can end the element early.
 */

/** The built-in stylesheets, as text (`styles.ts` imports them with Vite's `?inline`). */
export interface ExportStyles {
  /** The preview's styles (themes, Markdown, code, math, diagrams, charts, maps) and the export page layout, in order. */
  readonly base: readonly string[];
  /** KaTeX's stylesheet; its `url()`s name the woff2 fonts. */
  readonly katex: string;
}

/** A CSS `url(...)` token with its three quoting forms. Group 1, 2 or 3 is the URL. */
const URL_TOKEN = /url\(\s*(?:"([^"]*)"|'([^']*)'|([^)"'\s]*))\s*\)/gi;
const IMPORT_RULE = /@import\b[^;]*;?/gi;

function isDataUrl(url: string): boolean {
  return /^data:/i.test(url.trim());
}

/** The URLs of every `url()` in `css` that is not `data:`. */
export function externalUrls(css: string): string[] {
  const urls: string[] = [];
  for (const match of css.matchAll(URL_TOKEN)) {
    const url = match[1] ?? match[2] ?? match[3] ?? '';
    if (!isDataUrl(url)) urls.push(url);
  }

  return urls;
}

/** `css` with `</style` made harmless inside a `<style>` element. */
export function escapeStyleText(css: string): string {
  return css.replace(/<\/(style)/gi, '<\\/$1');
}

/** The user's stylesheet for the file: no `@import`, every non-`data:` `url()` replaced by `none`. */
export function neutralizeUserCss(css: string): string {
  return css.replace(IMPORT_RULE, '').replace(URL_TOKEN, (all, dq: string | undefined, sq: string | undefined, bare: string | undefined) => {
    const url = dq ?? sq ?? bare ?? '';
    return isDataUrl(url) ? all : 'none';
  });
}

/**
 * KaTeX's stylesheet with each font `url()` replaced by the `data:` URL `loadFont` returns for it (each distinct URL is
 * loaded once).
 */
export async function inlineFonts(css: string, loadFont: (url: string) => Promise<string>): Promise<string> {
  const distinct = [...new Set(externalUrls(css))];
  const loaded = new Map<string, string>();
  await Promise.all(
    distinct.map(async (url) => {
      const data = await loadFont(url);
      if (!/^data:font\/woff2;base64,[A-Za-z0-9+/]+=*$/.test(data)) throw new Error(`The font ${url} did not load as woff2.`);
      loaded.set(url, data);
    }),
  );
  return css.replace(URL_TOKEN, (all, dq: string | undefined, sq: string | undefined, bare: string | undefined) => {
    const url = dq ?? sq ?? bare ?? '';
    const data = loaded.get(url);
    return data === undefined ? all : `url("${data}")`;
  });
}

export interface StylesheetOptions {
  readonly styles: ExportStyles;
  /** The user's `preview.css` (empty when none). */
  readonly userCss: string;
  /** True when the document has math: only then are KaTeX's styles and fonts included. */
  readonly includeMath: boolean;
  /** Turns a font URL from KaTeX's stylesheet into a `data:font/woff2;base64,...` URL. */
  readonly loadFont: (url: string) => Promise<string>;
}

/** The whole `<style>` text of the file. Throws when a built-in style would still load something. */
export async function buildStylesheet(options: StylesheetOptions): Promise<string> {
  const parts: string[] = [];
  if (options.includeMath) parts.push(await inlineFonts(options.styles.katex, options.loadFont));
  parts.push(...options.styles.base);
  const builtIn = parts.join('\n');
  const left = externalUrls(builtIn);
  if (left.length > 0) throw new Error(`A built-in style still refers to ${left.slice(0, 3).join(', ')}; the export would not be self-contained.`);
  const user = options.userCss.trim().length === 0 ? '' : `\n/* The user's preview.css (settings folder, styles), applied last. */\n${neutralizeUserCss(options.userCss)}`;
  return escapeStyleText(builtIn + user);
}

/** Reads `blob` as a `data:` URL. */
export function blobToDataUrl(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = (): void => {
      const result = reader.result;
      if (typeof result === 'string') resolve(result);
      else reject(new Error('The font could not be read as a data URL.'));
    };
    reader.onerror = (): void => {
      reject(reader.error ?? new Error('The font could not be read.'));
    };
    reader.readAsDataURL(blob);
  });
}
