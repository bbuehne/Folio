import { defineConfig } from '@playwright/test';

const PORT = String(4173);
const ORIGIN = `http://127.0.0.1:${PORT}`;

export default defineConfig({
  testDir: 'tests/e2e',
  fullyParallel: true,
  forbidOnly: Boolean(process.env['CI']),
  reporter: 'list',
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
