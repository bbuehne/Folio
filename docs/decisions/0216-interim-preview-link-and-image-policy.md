# 0216. Interim preview link and image policy until sanitization and remote content land

- **Status:** Superseded by ADR 0230 (sanitization), 0231 (style), 0232 (links), 0233 (folder images)
  and 0234 (remote content), folio-7aq.5. The `patch.ts` checks stay as defence in depth (ADR 0230).
- **Date:** 2026-12-10
- **Task:** folio-7aq.14 (seam for folio-7aq.5)

## Context

The live preview runs in the app page, which has the bridge. The sanitizer, the remote-content
toggle and link handling through the host are folio-7aq.5 and later tasks. Until they land the
preview must not execute or load anything the document supplies, and clicking a link must not
navigate the page away from the editor.

## Decision

- **Raw HTML stays dropped** (the module default, ADR 0212). No `innerHTML`: the page builds DOM
  from the worker's light tree with `createElement`, `setAttribute` and `createTextNode`.
- **Second line of defence in `patch.ts`:** script-capable or embedding tags (script, style, iframe,
  frame, frameset, object, embed, link, meta, base, template, form, svg, math, noscript, portal,
  applet) become `span`; `on*`, `style`, `srcdoc` and `formaction` attributes are dropped; `href` is
  kept only for relative links and http, https and mailto (control characters and whitespace are
  stripped before reading the scheme); `src` is kept only on `img` and only for `data:image/`.
- **Images:** `applyPreviewUrlPolicy` (a hast transform passed through `toHast`'s
  `hastTransforms` seam) removes every image `src` except `data:image/`, keeps it in
  `data-folio-blocked-src`, adds the class `folio-blocked-image` and a title "Image not loaded: ...".
  Remote and relative images therefore make no request (asserted in Playwright: no blocked or
  unexpected request). Relative images need the host's file mapping, which is a later task.
- **Links:** an unsafe `href` moves to `data-folio-blocked-href`. Every click and middle click on a
  preview link is prevented; `#fragment` links scroll the preview to `user-content-<id>` or the exact
  id. Opening external links through the host (with the SPEC confirmation) is folio-7aq.5's.

## The seam for folio-7aq.5

folio-7aq.5 replaces `applyPreviewUrlPolicy` in `renderer.ts` (the `hastTransforms` list) with the
sanitizer stage and the remote-content policy, may switch `rawHtml` from `'drop'`, and replaces the
link click handler in `preview.ts` (`#onLinkClick`) with a bridge request. The `patch.ts` checks stay as
defence in depth unless that task decides otherwise in its own ADR.
