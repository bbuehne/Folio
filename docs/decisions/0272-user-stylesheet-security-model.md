# 0272. The user's stylesheet and the security model: trusted to restyle, never to reach the network

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.11

## Context

The user's own `preview.css` is trusted by the user (it is their file, in their profile). But CSS can carry network
requests (`url()`, `@import`, `@font-face`) and can restyle anything on the page, and Folio's preview exists to show
files agents rewrite, with remote content blocked by default (ADR 0234) and the document's content contained
(ADR 0231).

## Decision

- **The page CSP is not loosened** (`editor.html` is unchanged: `style-src 'self' 'unsafe-inline'`, `img-src 'self' data:
  blob: https:`, `font-src 'self' data:`, `connect-src 'self'`). Consequences for CSS, all tested:
  - `@import` in a constructable sheet is ignored by the engine and never fetched; as a `<style>` fallback the CSP
    `style-src 'self'` stops a remote one.
  - `@font-face` with a remote `src` is blocked by `font-src` before the network layer (no request reaches the filter).
  - A `url()` to an image (`background-image`, `list-style-image`, `mask`, `content`) is an **Image-context request**.
    The CSP allows `https:` images, so it reaches the WebView2 request filter, which answers 403 unless the document
    may load remote content (`AppPagePolicy`, ADR 0234): the same three-gate behaviour as a remote Markdown image. With
    "Load for this document" or the global setting on, the user's CSS can load remote images like a document can.
    Observed: Chromium upgrades an `http:` image URL in this position to `https:`, so it meets the same gate.
  - The CSS cannot read anything back and cannot make a non-image request.
  Verified in the real WebView2 with the real filter (`CustomCssTests.Remote_urls_in_the_stylesheet_are_refused_...`:
  `bg.png` and the upgraded `plain.png` are `RequestBlocked` as `Image`, the font and the import never reach the filter)
  and in Edge (`themes.spec.ts`, where the harness stands in for the filter).
- **No special treatment of `url()` in the file.** Rewriting or stripping them in Core would be a second, weaker
  copy of the CSP and the filter. If remote images in user CSS prove undesirable even when allowed, revisit by letting
  only `data:` through in `UserCssLayer`.
- **It may restyle the app's own chrome inside the page**, including the remote-content bar (hide it, recolour it).
  That is accepted: the protection is the *network refusal*, not the bar. A hidden bar still leaves the image blocked
  until the host's policy allows it (`themes.spec.ts`: "a stylesheet cannot make the remote-content bar load anything").
  The user who writes `display: none` on the bar has chosen not to see that images are blocked; they cannot be made
  to load by it.
- **Document containment is unchanged.** The style filter and `contain: paint` (ADR 0231) apply to the *document's*
  `style` attributes. User CSS is outside that filter by design, so a stylesheet rule such as `position: fixed` on
  `.folio-markdown *` can overlay the pane, though never outside it (`contain: paint` stays on the pane, and the user's
  sheet cannot remove it without naming it).
- **Size limit and failure** are ADR 0273. No script execution is possible through CSS in the engine (no `expression()`,
  no `javascript:` URLs in `url()` that execute).

## Consequences

- Trust model in one line: user CSS can change how the page looks and cannot cause a request the page, the CSP and the
  host filter would refuse for the document.
- A hostile `preview.css` needs write access to the user's roaming profile, which already allows replacing the app's
  settings; it is not a new boundary.
