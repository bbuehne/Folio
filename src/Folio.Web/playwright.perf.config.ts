/**
 * Performance measurements of the editor page (folio-8gx.1, folio-3ep; docs/PERFORMANCE.md). Not part of `test:e2e`
 * or `ci`: the specs are slow (50 MB documents) and print numbers rather than gate on them, except generous limits
 * that catch an order-of-magnitude regression. Run after `pnpm run build` with `pnpm run test:perf`.
 */
import { defineConfig } from '@playwright/test';
import base from './playwright.config';

export default defineConfig({
  ...base,
  testDir: 'tests/perf',
  fullyParallel: false,
  workers: 1,
  timeout: 600_000,
});
