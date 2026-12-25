/// <reference types="vite/client" />

/** Build id stamped by vite.config.ts `define` (ADR 0133). */
declare const __FOLIO_BUILD_ID__: string;

/** Which web view the bundle is built for (ADR 0884), replaced by the build. Not defined in Vitest. */
declare const __FOLIO_WEB_HOST__: 'webview2' | 'webkit' | undefined;
