/**
 * Keeps the reader's place in a notebook cell that is drawn again (folio-d64.9, ADR 0875). A cell that changed is a new element, so the place
 * is remembered as the cell (its id, else its position), the part of it at the top of the pane, and the distance to that part.
 */
export interface CellPlace {
  readonly id: string | null;
  readonly index: number;
  readonly part: number;
  readonly offset: number;
}

const PART = '[data-folio-nb]';

/** Where `top` (on the screen) is in `cell`, which reaches across it; undefined for something that is not a cell. */
export function captureCellPlace(cell: Element, top: number): CellPlace | undefined {
  if (!cell.hasAttribute('data-folio-nb')) return undefined;
  let part = 0;
  let from = cell.getBoundingClientRect().top;
  cell.querySelectorAll(PART).forEach((el, i) => {
    const at = el.getBoundingClientRect().top;
    if (at > top) return;
    part = i + 1; // 0 is the cell itself
    from = at;
  });
  return { id: cell.getAttribute('data-folio-cell'), index: indexOf(cell), part, offset: top - from };
}

/** Where on the screen the place is now; undefined when the cell is gone. */
export function topOfPlace(content: Element, place: CellPlace): number | undefined {
  const cell = (place.id === null ? undefined : content.querySelector(`[data-folio-cell="${place.id}"]`)) ?? content.children[place.index];
  if (cell?.hasAttribute('data-folio-nb') !== true) return undefined;
  const parts = [cell, ...cell.querySelectorAll(PART)];
  const box = cell.getBoundingClientRect();
  const part = parts[Math.min(place.part, parts.length - 1)] ?? cell;
  return Math.min(part.getBoundingClientRect().top + place.offset, Math.max(box.top, box.bottom - 1)); // never past a cell that got shorter
}

function indexOf(cell: Element): number {
  let index = 0;
  for (let at = cell.previousElementSibling; at !== null; at = at.previousElementSibling) index++;
  return index;
}

function keyOf(part: Element): string | undefined {
  const cell = part.closest('[data-folio-nb="code"]');
  if (cell === null) return undefined;
  return `${cell.getAttribute('data-folio-cell') ?? `#${String(indexOf(cell))}`} ${part.getAttribute('data-folio-more') ?? ''}`;
}

/** The "Show more" parts that are open. */
export function openedParts(content: Element): ReadonlySet<string> {
  const keys = new Set<string>();
  for (const part of content.querySelectorAll('details[data-folio-more][open]')) {
    const key = keyOf(part);
    if (key !== undefined) keys.add(key);
  }

  return keys;
}

/** Opens the parts again that a redraw of their cell closed. */
export function reopenParts(content: Element, opened: ReadonlySet<string>): void {
  if (opened.size === 0) return;
  for (const part of content.querySelectorAll('details[data-folio-more]')) {
    const key = keyOf(part);
    if (key !== undefined && opened.has(key)) part.setAttribute('open', '');
  }
}
