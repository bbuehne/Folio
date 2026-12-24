import { defineConfig } from '@playwright/test';

// The owner's PC hands out ports per checkout (CLAUDE.md, "Build and test"), so two checkouts can test at once. CI and other
// machines take the fallback. A bad value stops here: Vite would otherwise pick a port of its own.
const PORT = process.env['FOLIO_E2E_PORT'] ?? '4173';
if (!/^\d{4,5}$/.test(PORT) || Number(PORT) < 1024 || Number(PORT) > 65535) throw new Error(`FOLIO_E2E_PORT is not a port from 1024 to 65535: "${PORT}"`);
const ORIGIN = `http://127.0.0.1:${PORT}`;

export default defineConfig({
  testDir: 'tests/e2e',
  fullyParallel: true,
  forbidOnly: Boolean(process.env['CI']),
  reporter: 'list',
  // Visual baselines (snapshots.spec.ts, ADR 0320 to 0322) live in tests/e2e/__screenshots__/<spec>/<name>.png with no
  // platform or project suffix: Folio is Windows only and CI is the same OS, so one baseline serves both.
  snapshotPathTemplate: '{testDir}/__screenshots__/{testFileName}/{arg}{ext}',
  expect: {
    // Same engine and OS but possibly another Edge build or ClearType setting: antialiasing may differ, content may not.
    toHaveScreenshot: { animations: 'disabled', caret: 'hide', scale: 'css', threshold: 0.2, maxDiffPixelRatio: 0.01 },
  },
  use: {
    baseURL: ORIGIN,
    // WebView2 is Edge-based, so the installed Edge matches the production engine and needs no
    // browser download. Override with PLAYWRIGHT_CHANNEL=chromium (after
    // `pnpm exec playwright install chromium`) on machines without Edge.
    channel: process.env['PLAYWRIGHT_CHANNEL'] ?? 'msedge',
  },
  webServer: {
    // Serves the already-built dist/ (run `pnpm run build` first).
    command: `pnpm exec vite preview --host 127.0.0.1 --port ${PORT} --strictPort`,
    url: `${ORIGIN}/editor.html`,
    reuseExistingServer: !process.env['CI'],
    timeout: 60_000,
  },
});
