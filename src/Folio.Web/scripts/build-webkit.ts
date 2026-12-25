/**
 * Builds the pages for a WKWebView shell into `dist-webkit/` (ADR 0884): the same pages as `vite build`, with the WebKit
 * bridge transport and the origin `folio-app://app`. The LaTeX PDF view is not part of it: it has a channel of its own.
 *
 *   pnpm --dir src/Folio.Web run build:webkit
 */
import { resolve } from 'node:path';
import { build } from 'vite';

process.env.FOLIO_WEB_HOST = 'webkit'; // read by vite.config.ts, which vite loads below
const root = resolve(import.meta.dirname, '..');
await build({ root, configFile: resolve(root, 'vite.config.ts') });
