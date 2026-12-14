/**
 * The page's side of region cycling (Focus Next Region / Focus Previous Region, F6 and Shift+F6; folio-1nw, ADR 0821).
 *
 * The host owns the order across the whole window (folder tree, tab strip, banners, this page, the HTML view). The page only
 * says which of its regions are shown and which one holds the focused element (`view.regions`), gives one the keyboard when
 * asked (`view.focusRegion`), and names the region it forwards F6 from (`command.invoke` with `args.from`). Each region is a
 * small target object, so this module needs no Monaco and can be tested with plain DOM elements.
 */
import type { PageRegion, ViewRegionsResult } from '../bridge/protocol';

/** The page regions in the page's own order: the What changed bar is first in the page (ADR 0356), the outline last. */
export const PAGE_REGION_ORDER: readonly PageRegion[] = ['whatChanged', 'editor', 'preview', 'outline'];

/** The command ids of region cycling; the page adds `args.from` when it forwards their keys. */
export const REGION_COMMANDS: ReadonlySet<string> = new Set(['window.focusNextRegion', 'window.focusPreviousRegion']);

/**
 * The find commands (folio-6ov, ADR 0824): the page names the region their key was pressed in too, so the host knows whether
 * the user meant the editor or the preview.
 */
export const FIND_COMMANDS: ReadonlySet<string> = new Set(['search.find', 'search.findNext', 'search.findPrevious', 'search.replace']);

/** One region of the page. */
export interface RegionTarget {
  /** True while the region is shown and can take the keyboard. */
  isShown(): boolean;
  /** True when `element` is inside the region. */
  contains(element: Element): boolean;
  /** Gives the region the keyboard. */
  focus(): void;
}

export type RegionTargets = Partial<Record<PageRegion, RegionTarget>>;

/** The regions of `targets` shown now, in page order. */
export function visibleRegions(targets: RegionTargets): PageRegion[] {
  return PAGE_REGION_ORDER.filter((region) => targets[region]?.isShown() === true);
}

/** The shown region `element` is in, or undefined (no element, the body, or something outside every region). */
export function regionOf(targets: RegionTargets, element: Element | null): PageRegion | undefined {
  if (element === null) return undefined;
  return PAGE_REGION_ORDER.find((region) => {
    const target = targets[region];
    return target !== undefined && target.isShown() && target.contains(element);
  });
}

/** `view.regions`: the shown regions and the one holding `activeElement`. */
export function regionsAnswer(targets: RegionTargets, activeElement: Element | null): ViewRegionsResult {
  const focused = regionOf(targets, activeElement);
  return focused === undefined ? { regions: visibleRegions(targets) } : { regions: visibleRegions(targets), focused };
}

/** `view.focusRegion`: gives `region` the keyboard. False (nothing moves) when it is not shown, for example closed meanwhile. */
export function focusRegion(targets: RegionTargets, region: PageRegion): boolean {
  const target = targets[region];
  if (target === undefined || !target.isShown()) return false;
  target.focus();
  return true;
}

/**
 * The `command.invoke` arguments for a forwarded key: `{ from }` for the region and find commands, naming the region of `activeElement`
 * (`page` when it is in none), so the host knows the key came from this page and from where; undefined for every other command.
 */
export function forwardedArgs(commandId: string, targets: RegionTargets, activeElement: Element | null): Record<string, string> | undefined {
  if (!REGION_COMMANDS.has(commandId) && !FIND_COMMANDS.has(commandId)) return undefined;
  return { from: regionOf(targets, activeElement) ?? 'page' };
}
