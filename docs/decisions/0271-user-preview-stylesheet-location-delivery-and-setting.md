# 0271. The user's preview stylesheet: `styles\preview.css`, a watched store, delivered over the bridge

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.11

## Context

SPEC 4.1: "Users can drop a custom CSS file in the settings folder to override." ARCHITECTURE listed
`%APPDATA%\Folio\styles\*.css`, "sent to pages via the bridge, never mapped as a host", and a `theme.customCss`
event. `AppPaths.StylesDirectory` (`<roaming>\styles`) already existed, unused.

## Decision

- **One file: `<roaming root>\styles\preview.css`** (so `<data dir>\roaming\styles\preview.css` under `--data-dir`). One
  file, not `*.css`: a deterministic order and one size limit are simpler than a set, and the SPEC says "a CSS file".
  Folio never creates the file; `StartWatching` creates the empty `styles` folder so the user can find it.
- **`UserStyleStore` (Folio.Core, `Preview/`)** reads it, watches the folder (not the file, which may vanish) with a
  `FileSystemWatcher`, debounces 150 ms and guards with the content hash, exactly as the settings store does (ADR 0052),
  so in-place writes, temp-and-rename, delete-then-create and vim-style saves all apply. A locked file keeps the last good
  stylesheet and retries; a deleted file removes the stylesheet. It exposes an immutable `UserStyleSnapshot` and a
  `Changed` event (thread pool; the shell does not need to marshal because `EditorHostContext` is thread-safe).
- **Delivery over the bridge**, not a host-served resource: `HelloResult.customCss` (optional) so the first render is
  already styled, and a new H->W event `theme.customCss {css}` on every change (empty string removes it). The generated
  bridge types came from `protocol.ts` through `gen:bridge`; goldens `theme.customCss.event.json` and
  `bridge.hello.response.custom-css.json` were added to `tests/bridge-contract/valid`. Additive to protocol v1. A served
  resource would need a new app-origin route and a stylesheet `<link>`; the bridge keeps "styles never mapped as a host".
- **Applied as a constructable stylesheet** in `document.adoptedStyleSheets` (`UserCssLayer`), which sits after every
  document stylesheet in the cascade, so a user rule of equal specificity beats a built-in one, and which can be
  replaced or removed without touching the document. `<style data-folio-user-css>` appended last to `<head>` is the
  fallback where constructable sheets are missing.
- **Setting `markdown.customCss`** (default true, in the settings window under Previews): off ignores the file without
  deleting it. `EditorHostContext.CustomCss` is the effective value (file and setting), so toggling sends
  `theme.customCss` to every open page.
- **Scope:** the stylesheet applies to the whole editor page (Markdown preview, CSV table, remote-content bar), not to
  Monaco's editor (use the editor theme for that). It is not applied to HTML documents (they have their own isolated
  WebView, M4).
- **Override hooks.** Rules of equal specificity win by order. Variables: declare them on `.folio-markdown`, which is
  below `.folio-pane-preview` where the theme blocks declare them, so an override wins in every theme without
  specificity games (tested in light, dark and high contrast).

## Consequences

- Editing `preview.css` with any editor or an agent restyles open previews in about 150 ms plus a bridge hop, without
  re-rendering (UI test `A_preview_css_file_in_the_settings_folder_styles_the_preview_and_follows_edits`).
- A broken stylesheet cannot break rendering: the engine ignores invalid rules.
- Not built: multiple files, per-document CSS, a settings-window button that opens the folder, a status for "file too
  large" in the UI (it goes to the log as a warning).
