/**
 * Folio's Monaco themes (ADR 0124): Monaco's built-in `vs`, `vs-dark` and `hc-black` and `hc-light` with the
 * host's accent color on focus and cursor. `theme.changed` redefines them with the new accent.
 */
import type { ThemeInfo, ThemeMode } from '../bridge/protocol';
import type { Monaco } from './monacoSetup';

export function themeNameOf(mode: ThemeMode): string {
  switch (mode) {
    case 'dark':
      return 'folio-dark';
    case 'highContrast':
      return 'folio-hc';
    case 'highContrastLight':
      return 'folio-hc-light';
    default:
      return 'folio-light';
  }
}

/** A `#rrggbb` color from the host's CSS color, or undefined if it is not one Monaco accepts. */
export function hexColor(color: string): string | undefined {
  const c = color.trim();
  if (/^#[0-9a-fA-F]{6}$/.test(c)) return c.toLowerCase();
  if (/^#[0-9a-fA-F]{3}$/.test(c)) return `#${c.slice(1).replace(/./g, (d) => d + d)}`.toLowerCase();
  return undefined;
}

/**
 * `vs` and `vs-dark` give Monaco's menu and floating boxes no border, and a border without a color is not drawn (folio-kgc.41).
 * High contrast has its own.
 */
const LIGHT_BORDERS = { 'menu.border': '#cecece', 'widget.border': '#cecece' };
const DARK_BORDERS = { 'menu.border': '#454545', 'widget.border': '#454545' };

export function applyFolioThemes(monaco: Monaco, theme: ThemeInfo): void {
  const accent = hexColor(theme.accent);
  const accentColors: Record<string, string> = accent === undefined ? {} : { focusBorder: accent, 'editorCursor.foreground': accent };
  monaco.editor.defineTheme('folio-light', { base: 'vs', inherit: true, rules: [], colors: { ...LIGHT_BORDERS, ...accentColors } });
  monaco.editor.defineTheme('folio-dark', { base: 'vs-dark', inherit: true, rules: [], colors: { ...DARK_BORDERS, ...accentColors } });
  // High contrast keeps Monaco's own colors: an accent could lower the contrast.
  monaco.editor.defineTheme('folio-hc', { base: 'hc-black', inherit: true, rules: [], colors: {} });
  monaco.editor.defineTheme('folio-hc-light', { base: 'hc-light', inherit: true, rules: [], colors: {} });
}
