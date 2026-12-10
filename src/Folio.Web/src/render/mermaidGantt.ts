/**
 * Gantt time axis clean-up (folio-124, ADR 0391). DOM only through the Element it is given; used by `mermaidSvg.ts`.
 *
 * Mermaid's Gantt axis lets d3 choose the tick positions. For a span of a few days d3 chooses 12-hour (or finer)
 * ticks, but the default label format shows only the date, so the axis reads `2026-12-01 2026-12-01 2026-12-02
 * 2026-12-02 ...`, twice as many labels as fit. Mermaid has no setting for this: `tickInterval` is a fixed
 * interval that cannot suit every span, and `axisFormat` cannot know the span. Folio therefore removes, on each
 * axis of the rendered SVG, every tick whose label equals the label of the tick before it (the tick and its grid
 * line go together; the first tick of a run stays, which is the one at the start of the day). Labels that repeat
 * but are not neighbours (`%H:%M` over several days) are untouched.
 */

/** Removes the ticks of each `g.grid` axis in `svg` whose label equals the previous tick's label. Returns how many. */
export function dedupeGanttAxisTicks(svg: Element): number {
  let removed = 0;
  for (const axis of svg.querySelectorAll('g.grid')) {
    let previous: string | undefined;
    for (const tick of [...axis.children]) {
      if (tick.localName !== 'g' || !tick.classList.contains('tick')) continue;
      const label = tick.querySelector('text')?.textContent.trim();
      if (label === undefined || label === '') continue;
      if (label === previous) {
        tick.remove();
        removed++;
      } else {
        previous = label;
      }
    }
  }

  return removed;
}
