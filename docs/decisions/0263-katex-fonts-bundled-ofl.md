# 0263. KaTeX fonts bundled locally (woff2 only) under the SIL Open Font License 1.1

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.6

## Context

KaTeX needs its own fonts. SPEC rules out a CDN (offline, no remote requests from the app page), and
the license rule in THIRD_PARTY_NOTICES.md lists MIT, Apache-2.0, BSD, ISC, MPL-2.0 "or similarly
permissive". The fonts in katex 0.19.1 (`dist/fonts`, 20 faces in woff2, woff and ttf, 1.2 MB) state in
their own name tables (IDs 0, 13, 14, read 2026-12-10): Copyright (c) 2009-2010 Design Science, Inc.;
Copyright (c) 2014-2018 Khan Academy; Reserved Font Names KaTeX_*; "licensed under the SIL Open Font
License, Version 1.1". The archived katex-fonts repository's LICENSE file says MIT; the fonts' own
statement is the more specific and stricter one, so Folio follows OFL-1.1.

## Decision

- **License.** OFL-1.1 is accepted as "similarly permissive" for fonts: it allows use, bundling and
  redistribution with any software, including commercial; its conditions are that the fonts are not
  sold on their own, that the copyright and license travel with them, and that modified versions do not
  use the Reserved Font Names. Folio ships the fonts unmodified and never sells them alone. It is not
  copyleft for the software that bundles the fonts. Recorded in THIRD_PARTY_NOTICES.md; a notice ships
  in `web\licenses\katex\FONTS.txt`, and each font file carries its copyright and license statement.
  This is outside the literal allowlist, hence "Accepted (revisit)": the owner may decide otherwise
  (the alternative is a different math font, which KaTeX does not support well).
- **Bundling.** The fonts are served from the app origin like every other asset (CSP `font-src 'self'`
  is unchanged). `vite.config.ts` (`katexWoff2Only`) removes the woff and ttf fallbacks from
  `katex.min.css` before Vite resolves URLs, so only the 20 woff2 files (256,168 bytes) are emitted
  (WebView2 is Chromium and always takes woff2); the transform fails the build if the stylesheet format
  changes.
- **Loading.** The stylesheet is part of the editor page CSS; faces load on first use. The page's math
  renderer waits for `document.fonts` after a formula is laid out (ADR 0260), so render-complete is
  reached with the right glyphs (tested in Edge and WebView2: `document.fonts.check('16px KaTeX_Main')`).

## Consequences

- dist grows by 256 KB of fonts (the ttf/woff copies, about 950 KB, are not shipped).
- If the owner rules OFL out, the fallback is to drop bundled math fonts, which makes KaTeX output
  visibly wrong; there is no permissive drop-in.
