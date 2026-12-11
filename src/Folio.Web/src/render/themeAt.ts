/**
 * The preview theme in force at an element (folio-pq3, ADR 0614): the nearest `data-folio-theme`, which is the page's own
 * (`<html>`, set from `theme.changed`) unless a subtree carries its own. The export stage does when the host asks for a
 * document in another theme (`export.html` `theme`): its diagrams and charts are then drawn in that theme while the live
 * preview keeps the app's. `preview.css` gives such a subtree that theme's `--folio-md-*` values.
 */
export type PreviewTheme = 'light' | 'dark' | 'highContrast';

export const THEME_ATTRIBUTE_NAME = 'data-folio-theme';

function parse(value: string | null | undefined): PreviewTheme {
  return value === 'dark' || value === 'highContrast' ? value : 'light';
}

export function themeAt(el: Element): PreviewTheme {
  const own = el.closest(`[${THEME_ATTRIBUTE_NAME}]`);
  return parse((own ?? el.ownerDocument.documentElement).getAttribute(THEME_ATTRIBUTE_NAME));
}
