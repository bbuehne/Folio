/**
 * The behaviour tests in WebKit, the engine a macOS shell shows the pages in (folio-kgc.12). Not part of `test:e2e` or `ci`.
 * It is Playwright's own WebKit build: close to the system's WKWebView, not the same. Run after `pnpm run build` with
 * `pnpm run test:e2e:webkit`; install the browser once with `pnpm exec playwright install webkit`.
 *
 * WebKit on macOS does not stop at links and buttons with Tab; Option+Tab does. The app's web view is the same (folio-kgc.51), so
 * the tests press `nextControl` of tests/e2e/keys.ts there.
 */
import { defineConfig } from '@playwright/test';
import base from './playwright.config';

export default defineConfig({
  ...base,
  testIgnore: [
    'snapshots.spec.ts', // the baselines are of Edge on Windows
    // These use what Playwright offers only in Chromium: page.pdf and a CDP session.
    'exportPrint.spec.ts',
    'exportPrintPage.spec.ts',
    'fontWarmup.spec.ts',
  ],
  use: {
    ...base.use,
    browserName: 'webkit',
    channel: undefined,
  },
});
