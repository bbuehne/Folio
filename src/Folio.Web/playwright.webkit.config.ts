/**
 * The behaviour tests in WebKit, the engine a macOS shell shows the pages in (folio-kgc.12). Not part of `test:e2e` or `ci`.
 * It is Playwright's own WebKit build: close to the system's WKWebView, not the same. Run after `pnpm run build` with
 * `pnpm run test:e2e:webkit`; install the browser once with `pnpm exec playwright install webkit`.
 *
 * On 2026-12-23 378 of 384 passed on macOS. The six that fail, none looked into further than this:
 * - charts, "a runaway spec": the test's regular expression ends by itself in WebKit, so nothing has to be stopped.
 * - copyRichText, "Ctrl+C in the preview": the browser's own copy key is Cmd+C on macOS.
 * - monaco, "theme.changed" and "settings.changed", and reload, "a reader scrolled away": they read Monaco's elements, which
 *   differ where it types into a textarea.
 * - reload, "is reachable and usable from the keyboard": WebKit on macOS does not stop at buttons with Tab by default. Whether
 *   the app's web view should is a question for the shell.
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
    // Monaco picks its key bindings by the user agent, and the tests press the Windows ones: Folio has no macOS shortcuts yet
    // (folio-kgc.4). Take this line out with them.
    userAgent: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15',
  },
});
