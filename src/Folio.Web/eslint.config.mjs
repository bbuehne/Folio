import js from '@eslint/js';
import { defineConfig, globalIgnores } from 'eslint/config';
import globals from 'globals';
import tseslint from 'typescript-eslint';

export default defineConfig(
  globalIgnores(['dist/', 'dist-webkit/', 'node_modules/', 'test-results/', 'playwright-report/']),
  {
    files: ['**/*.{ts,mjs}'],
    extends: [js.configs.recommended, tseslint.configs.strictTypeChecked],
    languageOptions: {
      globals: { ...globals.browser },
      parserOptions: {
        projectService: { allowDefaultProject: ['eslint.config.mjs'] },
        tsconfigRootDir: import.meta.dirname,
      },
    },
  },
  {
    // Node-side tooling: configs, tests and generator scripts.
    files: ['*.config.{ts,mjs}', 'tests/**/*.ts', 'scripts/**/*.ts'],
    languageOptions: { globals: { ...globals.node } },
  },
  {
    // Plain JS config file: no type information.
    files: ['eslint.config.mjs'],
    extends: [tseslint.configs.disableTypeChecked],
  },
  {
    // ADR 0203: the PDF view runs pdf.js on user content in the user-content WebView2, with no bridge. Its module may import
    // only itself and pdfjs-dist: never the bridge, Monaco, the editor or the renderers.
    files: ['src/pdfview/**/*.ts'],
    rules: {
      'no-restricted-imports': [
        'error',
        {
          patterns: [
            {
              regex: '^monaco-editor(/|$)',
              message: 'src/pdfview must not import Monaco (ADR 0203: user content, no app code).',
            },
            {
              regex: '^[.][.]/',
              message: 'src/pdfview must not import other Folio modules (ADR 0203: the PDF view page has no bridge).',
            },
          ],
        },
      ],
    },
  },
  {
    // ADR 0203: pdf.js is only for the PDF view page; the app pages (which hold the bridge) never load it.
    files: ['src/**/*.ts'],
    ignores: ['src/pdfview/**'],
    rules: {
      'no-restricted-imports': [
        'error',
        {
          patterns: [{ regex: '^pdfjs-dist(/|$)', message: 'pdf.js runs only in the PDF view page (src/pdfview, ADR 0203).' }],
        },
      ],
    },
  },
  {
    // ARCHITECTURE 1.2 item 4: src/markdown is a pure, DOM-free, Monaco-free, bridge-free module.
    files: ['src/markdown/**/*.ts'],
    rules: {
      'no-restricted-imports': [
        'error',
        {
          patterns: [
            {
              regex: '^monaco-editor(/|$)',
              message: 'src/markdown must not import Monaco (ARCHITECTURE 1.2 item 4).',
            },
            {
              regex: '^([.][.]/)+(bridge|render|views)(/|$)',
              message:
                'src/markdown must not import bridge, render or views (ARCHITECTURE 1.2 item 4).',
            },
          ],
        },
      ],
    },
  },
);
