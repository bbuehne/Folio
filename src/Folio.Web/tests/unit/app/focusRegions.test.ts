import { afterEach, describe, expect, it } from 'vitest';
import type { PageRegion } from '../../../src/bridge/protocol';
import { focusRegion, forwardedArgs, PAGE_REGION_ORDER, regionOf, regionsAnswer, visibleRegions, type RegionTargets } from '../../../src/views/focusRegions';

/** One region as a plain element: shown unless `hidden`, focused through its first button (or itself). */
function target(element: HTMLElement): RegionTargets[PageRegion] & { focusCount: number } {
  const t = {
    focusCount: 0,
    isShown: () => !element.hidden,
    contains: (e: Element) => element.contains(e),
    focus: () => {
      t.focusCount++;
      (element.querySelector('button') ?? element).focus();
    },
  };
  return t;
}

function region(id: string, withButton = true): HTMLElement {
  const element = document.createElement('div');
  element.id = id;
  element.tabIndex = -1;
  if (withButton) element.append(document.createElement('button'));
  document.body.append(element);
  return element;
}

describe('page regions (folio-1nw, ADR 0821)', () => {
  afterEach(() => {
    document.body.replaceChildren();
  });

  it('lists the shown regions in page order whatever order the targets were given in', () => {
    const outline = region('outline');
    const editor = region('editor');
    const preview = region('preview');
    const bar = region('bar');
    bar.hidden = true;
    const targets: RegionTargets = { outline: target(outline), preview: target(preview), editor: target(editor), whatChanged: target(bar) };
    expect(PAGE_REGION_ORDER).toEqual(['whatChanged', 'editor', 'preview', 'outline']);
    expect(visibleRegions(targets)).toEqual(['editor', 'preview', 'outline']);
    bar.hidden = false;
    preview.hidden = true;
    expect(visibleRegions(targets)).toEqual(['whatChanged', 'editor', 'outline']);
  });

  it('names the region of the focused element, and none for the body or a hidden region', () => {
    const editor = region('editor');
    const preview = region('preview');
    const targets: RegionTargets = { editor: target(editor), preview: target(preview) };
    const inPreview = preview.querySelector('button');
    expect(regionOf(targets, inPreview)).toBe('preview');
    expect(regionOf(targets, document.body)).toBeUndefined();
    expect(regionOf(targets, null)).toBeUndefined();
    preview.hidden = true;
    expect(regionOf(targets, inPreview)).toBeUndefined();
  });

  it('answers view.regions with the shown regions and the focused one', () => {
    const editor = region('editor');
    const preview = region('preview');
    const targets: RegionTargets = { editor: target(editor), preview: target(preview) };
    preview.querySelector('button')?.focus();
    expect(regionsAnswer(targets, document.activeElement)).toEqual({ regions: ['editor', 'preview'], focused: 'preview' });
    (document.activeElement as HTMLElement | null)?.blur();
    expect(regionsAnswer(targets, document.activeElement)).toEqual({ regions: ['editor', 'preview'] });
  });

  it('focuses a shown region and refuses a hidden or unknown one', () => {
    const editor = region('editor');
    const outline = region('outline');
    const editorTarget = target(editor);
    const outlineTarget = target(outline);
    const targets: RegionTargets = { editor: editorTarget, outline: outlineTarget };
    expect(focusRegion(targets, 'outline')).toBe(true);
    expect(document.activeElement).toBe(outline.querySelector('button'));
    outline.hidden = true;
    expect(focusRegion(targets, 'outline')).toBe(false);
    expect(outlineTarget.focusCount).toBe(1);
    expect(focusRegion(targets, 'whatChanged')).toBe(false);
    expect(focusRegion(targets, 'editor')).toBe(true);
    expect(editorTarget.focusCount).toBe(1);
  });

  it('adds args.from only to the region and find commands, naming the focused region or page', () => {
    const editor = region('editor');
    const targets: RegionTargets = { editor: target(editor) };
    editor.querySelector('button')?.focus();
    expect(forwardedArgs('window.focusNextRegion', targets, document.activeElement)).toEqual({ from: 'editor' });
    expect(forwardedArgs('window.focusPreviousRegion', targets, document.body)).toEqual({ from: 'page' });
    expect(forwardedArgs('file.save', targets, document.activeElement)).toBeUndefined();
    // The find commands (folio-6ov, ADR 0824) say where the key was pressed, so the host knows which view the user meant.
    for (const id of ['search.find', 'search.findNext', 'search.findPrevious', 'search.replace']) {
      expect(forwardedArgs(id, targets, document.activeElement)).toEqual({ from: 'editor' });
    }
    expect(forwardedArgs('search.findInFiles', targets, document.activeElement)).toBeUndefined();
  });
});
