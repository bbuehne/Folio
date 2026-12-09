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
    },
  };
}

// `base: './'` keeps asset URLs relative so the build works under the WebView2 virtual host
// mapping https://app.folio.invalid/ and under any local preview origin.
export default defineConfig({
  base: './',
  plugins: [monacoNotices()],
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
