import { resolve } from 'node:path';
import { defineConfig } from 'vite';

// `base: './'` keeps asset URLs relative so the build works under the WebView2 virtual host
// mapping https://app.folio.invalid/ and under any local preview origin.
export default defineConfig({
  base: './',
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    rolldownOptions: {
      input: {
        editor: resolve(import.meta.dirname, 'editor.html'),
      },
    },
  },
});
