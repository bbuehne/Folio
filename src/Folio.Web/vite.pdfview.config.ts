import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { defineConfig, type Plugin } from 'vite';

/**
 * The PDF view page (folio-7kw.4, ADR 0203), built on its own into dist/pdfview after the main build. A separate build keeps
 * the folder the host serves to the PDF view (https://pdf.folio.invalid/) to exactly this page, pdf.js, its worker and its
 * image decoders: no chunk of the editor page (bridge, Monaco, renderers) is reachable from the PDF view's origin.
 */

const PDFJS = resolve(import.meta.dirname, 'node_modules/pdfjs-dist');

/**
 * For a WKWebView (ADR 0894): the page goes next to the other WebKit pages, with pdf.js's legacy build. The modern one calls functions
 * (Map.getOrInsertComputed, Math.sumPrecise, Promise.try) that the WebKit of a supported macOS may lack; the legacy one brings them along.
 */
const WEBKIT = process.env.FOLIO_WEB_HOST === 'webkit';
const LEGACY = [
  { find: /^pdfjs-dist$/, replacement: 'pdfjs-dist/legacy/build/pdf.mjs' },
  { find: /^pdfjs-dist\/build\//, replacement: 'pdfjs-dist/legacy/build/' },
  { find: /^pdfjs-dist\/web\/pdf_viewer\.mjs$/, replacement: 'pdfjs-dist/legacy/web/pdf_viewer.mjs' },
];

/**
 * pdf.js's WebAssembly image decoders (JPEG 2000, JBIG2/CCITT, ICC colour) with their JS fallbacks and licenses, served at
 * pdfjs/wasm/ (the page passes that as `wasmUrl`). Not shipped: quickjs-eval (PDF scripting, never enabled), the standard fonts
 * (Liberation is GPL-2.0 with a font exception, outside the license allowlist; system fonts stand in, and Tectonic embeds every
 * font it uses), the CMaps and ICC profiles (TeX output does not need them). ADR 0203.
 */
const WASM_FILES = [
  'openjpeg.wasm',
  'openjpeg_nowasm_fallback.js',
  'jbig2.wasm',
  'jbig2_nowasm_fallback.js',
  'qcms_bg.wasm',
  'LICENSE_OPENJPEG',
  'LICENSE_PDFJS_OPENJPEG',
  'LICENSE_JBIG2',
  'LICENSE_PDFJS_JBIG2',
  'LICENSE_QCMS',
  'LICENSE_PDFJS_QCMS',
];

function pdfjsAssets(): Plugin {
  return {
    name: 'folio-pdfjs-assets',
    apply: 'build',
    generateBundle() {
      for (const file of WASM_FILES) {
        this.emitFile({ type: 'asset', fileName: `pdfjs/wasm/${file}`, source: readFileSync(resolve(PDFJS, 'wasm', file)) });
      }

      // Apache-2.0: the license travels with the minified copy.
      this.emitFile({ type: 'asset', fileName: 'licenses/pdfjs-dist/LICENSE.txt', source: readFileSync(resolve(PDFJS, 'LICENSE'), 'utf8') });
      if (WEBKIT) {
        // MIT: the legacy build has core-js 3.51.0 inside, without its license text.
        this.emitFile({ type: 'asset', fileName: 'licenses/core-js/LICENSE.txt', source: readFileSync(resolve(import.meta.dirname, 'licenses/core-js.txt'), 'utf8') });
      }
    },
  };
}

/**
 * The page's bundle may contain exactly one third-party package, pdfjs-dist. A new one fails the build until
 * THIRD_PARTY_NOTICES.md and this check are updated.
 */
function pdfviewClosure(): Plugin {
  return {
    name: 'folio-pdfview-closure',
    apply: 'build',
    generateBundle(_options, bundle) {
      const packages = new Set<string>();
      for (const out of Object.values(bundle)) {
        if (out.type !== 'chunk') continue;
        for (const id of out.moduleIds) {
          const m = /[\\/]node_modules[\\/](?:\.pnpm[\\/][^\\/]+[\\/]node_modules[\\/])?((?:@[^\\/]+[\\/])?[^\\/]+)[\\/]/.exec(id.replace(/\0/g, ''));
          if (m?.[1] !== undefined) packages.add(m[1].replace(/\\/g, '/'));
        }
      }

      const unexpected = [...packages].filter((p) => p !== 'pdfjs-dist');
      if (unexpected.length > 0) this.error(`pdfviewClosure: the PDF view bundles ${unexpected.join(', ')}; add its notice (THIRD_PARTY_NOTICES.md) and update this check.`);
      if (!packages.has('pdfjs-dist')) this.error('pdfviewClosure: the PDF view no longer bundles pdfjs-dist; update this check and the notices.');
    },
  };
}

export default defineConfig({
  base: './',
  resolve: { alias: WEBKIT ? LEGACY : [] },
  plugins: [pdfjsAssets(), pdfviewClosure()],
  build: {
    outDir: WEBKIT ? 'dist-webkit/pdfview' : 'dist/pdfview',
    emptyOutDir: true,
    // pdf.js and its worker are read from the app folder through the host, never downloaded.
    chunkSizeWarningLimit: 2048,
    // No source maps in the shipped folder (the main build ships none either).
    sourcemap: false,
    rolldownOptions: {
      input: {
        'pdf-viewer': resolve(import.meta.dirname, 'pdf-viewer.html'),
      },
    },
  },
});
