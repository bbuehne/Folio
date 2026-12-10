# 0266. Code blocks: copy button through the async clipboard, one page-wide line-number toggle

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-7aq.10

## Context

SPEC 4.1 asks for a copy button per code block and a line-number toggle. The button must not be part
of copied text. The preview page runs in WebView2, whose permission handler (`AppPageLockdown`) denies
every permission *request*; whether `navigator.clipboard.writeText` works there needed checking. The
toggle could be per block or global.

## Decision

- **Toolbar.** The page renderer of the `code` kind (ADR 0260, `pageBlocks.ts`) adds
  `div.folio-code-tools` with two buttons to each new code block. It is app UI added after
  sanitization, holds no text nodes (labels are CSS generated content plus `aria-label`), and is
  `user-select: none`, so selecting and copying a block never includes it. Clicks are delegated on the
  preview root, so cloned blocks work.
- **Copy** writes the `code` element's `textContent`, which is exactly the code (line numbers are
  generated content, see below, never text). It uses `navigator.clipboard.writeText`, falling back to a
  hidden textarea and `execCommand('copy')` if the async clipboard rejects (for example when the page is
  not focused). Checked in a real WebView2 (App.Wpf `PreviewRenderTests`): `navigator.clipboard` exists,
  the context is secure and `navigator.permissions.query({ name: 'clipboard-write' })` is `granted`
  without any prompt, so no bridge message is needed. The tests never write the machine's clipboard
  (Playwright and Vitest use a fake clipboard). Shown as "Copied" for 1.5 s, "Copy failed" otherwise.
- **Line numbers: one page-wide toggle**, not per block. Per-block state would be lost whenever a block
  is re-rendered (its key changes on every edit to it) and would need persistence keyed by content.
  The toggle sets `folio-code-line-numbers` on the preview root; numbers are a CSS counter on
  `.line::before`, so they cost no DOM, are not selectable and never copied. The choice is remembered in
  `localStorage` (`folio.preview.codeLineNumbers`) for the page's origin, so it survives reloads; it is
  not a Folio setting yet (no host settings change, which folio-7aq.11 owns).

## Consequences

- Revisit: promote the toggle to a real setting (settings schema + `settings.changed`) when the
  settings UI covers the preview.
- The fallback `execCommand('copy')` is deprecated but is the only synchronous path; it is used only
  after the async clipboard fails.
