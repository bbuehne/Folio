# 0353. Change highlight: whole lines, a 1.8 s CSS fade, reduced motion removes the animation not the highlight, three themes

- **Status:** Accepted (revisit)
- **Date:** 2026-12-10
- **Task:** folio-e33.7.

## Decision

- **Raw view.** The decorations are whole lines (`isWholeLine`), one per merged run of changed lines (ADR 0355), class `folio-host-change` plus a 3 px margin bar
  (`folio-host-change-margin`). They were character ranges before, which for a one-character change showed a speck. The collection is cleared after
  `CHANGE_HIGHLIGHT_MS` (1800 ms), by a timer in `monacoAdapter.ts`; a new highlight replaces the old; `setModel` clears them.
- **Rendered view.** `LivePreview` adds the class `folio-changed` and `data-folio-changed="true"` to the matching top-level blocks and removes both after the same time (ADR 0355).
- **The fade is CSS** (`src/editor/changed.css`): `@keyframes folio-changed-fade` from the theme tint to transparent over 1.8 s, `animation-fill-mode: forwards`. JS only
  decides which elements carry the class and when it goes. The earlier `transition: background-color` in `editor.css` could never run (the class is added at its final value) and is removed.
- **Reduced motion.** The animation is turned off, never the highlight: the tint is shown at full strength for the same 1.8 s and then removed. The off switch is the CSS media query
  `prefers-reduced-motion: reduce` **or** `html[data-folio-reduced-motion]`, which `monacoAdapter.setTheme` sets from `ThemeInfo.reducedMotion` (the host's own flag, which follows
  the OS animation setting in WPF). Both are tested: with the host flag only, with the OS preference only (Playwright `emulateMedia`).
- **Themes.** Variables on `:root` with a value set per theme, like the diff view: light (amber tint `rgba(255,200,0,.3)`, bar `#d89c00`), dark (tint `.22`), high contrast
  (no tint: a 1 px orange outline and the orange margin bar). `forced-colors: active` uses `Highlight` outlines and drops the tint. Looked at by eye in light, dark and high contrast, in split mode (screenshots taken during development, not saved as baselines: a 1.8 s transient is not a stable snapshot).

## Consequences

- Colours are not part of the `--folio-md-*` contract of ADR 0274 (that is for the user's preview stylesheet); a user stylesheet can still restyle `.folio-changed` since it loads last.
- The highlight is not announced to screen readers; the bar's status text is (ADR 0356).
