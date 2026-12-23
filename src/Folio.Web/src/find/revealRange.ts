/**
 * Scrolls every scrolling box between `range` and `root` so that the range is in view, below `topInset` pixels of `root` that are
 * covered (the find bar). A range that is in view moves nothing.
 */
export function revealRange(root: HTMLElement, range: Range, topInset = 0): void {
  const margin = 32;
  const start = range.startContainer;
  let element: Element | null = start instanceof Element ? start : start.parentElement;
  while (element !== null) {
    if (element instanceof HTMLElement && scrolls(element)) {
      const rect = range.getBoundingClientRect();
      const box = element.getBoundingClientRect();
      const top = box.top + (element === root ? topInset : 0);
      if (rect.top < top + margin || rect.bottom > box.bottom - margin) {
        element.scrollTop += rect.top - (top + box.bottom) / 2 + rect.height / 2;
      }

      if (rect.left < box.left || rect.right > box.right) {
        element.scrollLeft += rect.left - box.left - box.width / 3;
      }
    }

    if (element === root) break;
    element = element.parentElement;
  }
}

function scrolls(element: HTMLElement): boolean {
  if (element.scrollHeight <= element.clientHeight && element.scrollWidth <= element.clientWidth) return false;
  const style = getComputedStyle(element);
  return /(auto|scroll)/u.test(style.overflowY) || /(auto|scroll)/u.test(style.overflowX);
}
