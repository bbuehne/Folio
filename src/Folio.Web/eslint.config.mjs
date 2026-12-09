import js from '@eslint/js';
import { defineConfig, globalIgnores } from 'eslint/config';
import globals from 'globals';
import tseslint from 'typescript-eslint';

export default defineConfig(
  globalIgnores(['dist/', 'node_modules/', 'test-results/', 'playwright-report/']),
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
