/**
 * Build id the page sends in `bridge.hello` (ARCHITECTURE 6.3). The host compares it with its own
 * (`EditorWebViewOptions.BuildId`, default `dev`); a mismatch is only a logged warning. Stamping a
 * real per-build id into both the bundle and Folio.exe belongs with release packaging (ADR 0092).
 */
export const PAGE_BUILD_ID = 'dev';
