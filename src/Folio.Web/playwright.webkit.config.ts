/**
 * The behaviour tests in WebKit, the engine a macOS shell shows the pages in (folio-kgc.12). Not part of `test:e2e` or `ci`.
 * It is Playwright's own WebKit build: close to the system's WKWebView, not the same. Run after `pnpm run build` with
 * `pnpm run test:e2e:webkit`; install the browser once with `pnpm exec playwright install webkit`.
 *
 * On 2026-12-29 two of about 505 failed on macOS: reload, "is reachable and usable from the keyboard", and issues, "from id to
 * id". WebKit on macOS does not stop at buttons and links with Tab by default. Whether the app's web view does is still to be
 * looked at in the app (folio-kgc.51).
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
