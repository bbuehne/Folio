import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { defineConfig, type Plugin } from 'vite';

/**
 * Ships Monaco's license and its third-party notices next to the bundle (MIT requires the notice
 * to travel with copies; minification drops the source headers). THIRD_PARTY_NOTICES.md points here.
 */
function monacoNotices(): Plugin {
  const dir = resolve(import.meta.dirname, 'node_modules/monaco-editor');
  return {
    name: 'folio-monaco-notices',
    apply: 'build',
    generateBundle() {
      for (const [from, to] of [
        ['LICENSE', 'licenses/monaco-editor/LICENSE.txt'],
        ['ThirdPartyNotices.txt', 'licenses/monaco-editor/ThirdPartyNotices.txt'],
      ] as const) {
        this.emitFile({ type: 'asset', fileName: to, source: readFileSync(resolve(dir, from), 'utf8') });
      }

      // DOMPurify (folio-7aq.5) is dual-licensed MPL-2.0 OR Apache-2.0; Folio uses it under Apache-2.0,
      // which also asks for the license text to travel with the minified copy.
      this.emitFile({
        type: 'asset',
        fileName: 'licenses/dompurify/LICENSE.txt',
        source: readFileSync(resolve(import.meta.dirname, 'node_modules/dompurify/LICENSE'), 'utf8'),
      });
    },
  };
}

/**
 * KaTeX's stylesheet lists each font as woff2, woff and ttf. WebView2 (Chromium) always takes woff2, so
 * the woff and ttf fallbacks would only add about 950 KB of unused files to dist (ADR 0263). This drops
 * them from the `src:` lists before Vite resolves the URLs, so only the woff2 files are emitted.
 */
function katexWoff2Only(): Plugin {
  return {
    name: 'folio-katex-woff2-only',
    enforce: 'pre',
    transform(code, id) {
      if (!/[\\/]katex[\\/]dist[\\/]katex(?:\.min)?\.css$/.test(id)) return null;
      const out = code.replace(/,\s*url\([^)]*\.(?:woff|ttf)\)\s*format\("(?:woff|truetype)"\)/g, '');
      if (/\.(?:woff|ttf)\)/.test(out)) throw new Error('katexWoff2Only: a woff/ttf font URL is left in katex.css; the stylesheet format changed.');
      return { code: out, map: null };
    },
  };
}

/** License texts that must travel with the minified copies of KaTeX and Shiki (MIT). */
function renderNotices(): Plugin {
  const files: [string, string][] = [
    ['node_modules/katex/LICENSE', 'licenses/katex/LICENSE.txt'],
    ['node_modules/shiki/LICENSE', 'licenses/shiki/LICENSE.txt'],
  ];
  return {
    name: 'folio-render-notices',
    apply: 'build',
    generateBundle() {
      for (const [from, to] of files) this.emitFile({ type: 'asset', fileName: to, source: readFileSync(resolve(import.meta.dirname, from), 'utf8') });
      this.emitFile({
        type: 'asset',
        fileName: 'licenses/katex/FONTS.txt',
        source:
          'The KaTeX fonts (assets/KaTeX_*.woff2) are licensed under the SIL Open Font License, Version 1.1,\n' +
          'with Reserved Font Names KaTeX_*. Copyright (c) 2009-2010, Design Science, Inc. (www.mathjax.org);\n' +
          'Copyright (c) 2014-2018 Khan Academy (www.khanacademy.org). The copyright notice and license\n' +
          'statement are embedded in each font file (name table, IDs 0, 13 and 14). License: https://openfontlicense.org\n' +
          'The fonts are shipped unmodified, as published in the katex npm package (ADR 0263).\n',
      });
    },
  };
}

const BUILD_ID = process.env.FOLIO_BUILD_ID ?? 'dev';

/**
 * Writes the build id the bundle was stamped with to dist/folio-build-id.txt (ADR 0133), so the MSBuild web step can
 * tell that a dist built by hand (`pnpm run build`, id `dev`) does not belong to the current Folio.exe and rebuild it.
 */
function buildIdFile(): Plugin {
  return {
    name: 'folio-build-id',
    apply: 'build',
    generateBundle() {
      this.emitFile({ type: 'asset', fileName: 'folio-build-id.txt', source: BUILD_ID });
    },
  };
}

/**
 * The render worker has no DOM (ADR 0213), but Vite resolves packages with the `browser` export
 * condition, and decode-named-character-reference (used by micromark for `&name;` references) maps
 * `browser` to `index.dom.js`, which decodes through `document.createElement`. Its `worker` and
 * default entry (`index.js`, a lookup table) is the right one inside a worker, so worker bundles get it.
 */
function workerSafeEntityDecoder(): Plugin {
  return {
    name: 'folio-worker-entity-decoder',
    enforce: 'pre',
    async resolveId(source, importer, options) {
      if (source !== 'decode-named-character-reference') return null;
      const resolved = await this.resolve(source, importer, { ...options, skipSelf: true });
      if (resolved === null) return null;
      return { ...resolved, id: resolved.id.replace(/index\.dom\.js$/, 'index.js') };
    },
  };
}

// `base: './'` keeps asset URLs relative so the build works under the WebView2 virtual host
// mapping https://app.folio.invalid/ and under any local preview origin.
export default defineConfig({
  base: './',
  // The build id Folio.exe also carries (ADR 0133); MSBuild passes it as FOLIO_BUILD_ID. Standalone web builds,
  // Vitest and Playwright runs have none and use 'dev', like the test hosts.
  define: {
    __FOLIO_BUILD_ID__: JSON.stringify(BUILD_ID),
  },
  plugins: [katexWoff2Only(), monacoNotices(), renderNotices(), buildIdFile()],
  // Worker bundles (Monaco's editor worker, the Markdown render worker) are built separately.
  worker: {
    // ES module workers (ADR 0264): the render worker loads KaTeX and each Shiki grammar as its own chunk
    // on first use; the classic (iife) format cannot split chunks and would inline every grammar.
    format: 'es',
    plugins: () => [workerSafeEntityDecoder()],
  },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    // The editor chunk is Monaco's core (about 3.5 MB, ADR 0121). It is read from the app folder
    // through the WebView2 virtual host, never downloaded, so the 500 kB network-oriented warning
    // does not apply. The limit still flags growth well beyond today's size.
    chunkSizeWarningLimit: 4096,
    rolldownOptions: {
      input: {
        editor: resolve(import.meta.dirname, 'editor.html'),
      },
    },
  },
});
