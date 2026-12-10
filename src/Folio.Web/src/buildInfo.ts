/**
 * Build id the page sends in `bridge.hello` (ARCHITECTURE 6.3, ADR 0133). The Folio.App.Wpf build computes one id
 * (version + commit) and stamps it into both Folio.exe and this bundle (vite.config.ts `define`), so the host sees
 * the same string; a mismatch means a stale `web\` folder and is logged. Builds outside MSBuild use `dev`.
 */
export const PAGE_BUILD_ID: string = __FOLIO_BUILD_ID__;
