/**
 * One polite live region for what the page says without moving the focus (folio-d64.2.1, ADR 0834): "4 places changed
 * outside Folio" after an outside write, "Content removed here" when F8 stops at a deletion. Visually hidden, outside every
 * pane, so it speaks in every view mode.
 */
export class LiveAnnouncer {
  readonly element: HTMLElement;
  #timer: ReturnType<typeof setTimeout> | undefined;

  constructor(doc: Document) {
    const el = doc.createElement('div');
    el.className = 'folio-sr-only';
    el.id = 'folio-live-announcer';
    el.setAttribute('role', 'status');
    el.setAttribute('aria-live', 'polite');
    el.setAttribute('aria-atomic', 'true');
    doc.body.append(el);
    this.element = el;
  }

  /** Speaks `text`. The region is emptied first, so the same words twice in a row are read twice. */
  announce(text: string): void {
    if (this.#timer !== undefined) clearTimeout(this.#timer);
    this.element.textContent = '';
    this.#timer = setTimeout(() => {
      this.#timer = undefined;
      this.element.textContent = text;
    }, 30);
  }
}

/** The announcement for an outside write that marked `places` places. */
export function changedPlacesText(places: number): string {
  return places === 1 ? '1 place changed outside Folio' : `${String(places)} places changed outside Folio`;
}
