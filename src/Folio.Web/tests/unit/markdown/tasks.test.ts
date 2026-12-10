import { describe, expect, it } from 'vitest';
import { planTaskToggle, taskMarkerOffset } from '../../../src/markdown';

/** Applies a plan's edit to `text`. */
function apply(text: string, markerOffset: number, shown?: boolean): string {
  const plan = planTaskToggle(text, markerOffset, shown);
  if (!plan.ok) throw new Error(plan.reason);
  return text.slice(0, plan.edit.offset) + plan.edit.insert + text.slice(plan.edit.offset + 1);
}

describe('planTaskToggle', () => {
  it('turns [ ] into [x], and [x] and [X] into [ ], changing one character', () => {
    expect(apply('- [ ] a\n', 2)).toBe('- [x] a\n');
    expect(apply('- [x] a\n', 2)).toBe('- [ ] a\n');
    expect(apply('- [X] a\n', 2)).toBe('- [ ] a\n');
  });

  it('reports the state after the edit', () => {
    expect(planTaskToggle('- [ ] a', 2)).toEqual({ ok: true, edit: { offset: 3, insert: 'x', checked: true } });
    expect(planTaskToggle('- [X] a', 2)).toEqual({ ok: true, edit: { offset: 3, insert: ' ', checked: false } });
  });

  it('leaves EOLs, indentation, markers, trailing blanks and following text untouched', () => {
    const text = '  1.  [ ] 日本語 😀  \r\n\t- [x] b\r\n> * [ ] c   \r\n';
    const out = apply(text, text.indexOf('[ ]'));
    expect(out).toBe(text.replace('[ ]', '[x]'));
    expect(out.length).toBe(text.length);
  });

  it('accepts blockquotes, nesting on one line and ordered markers', () => {
    for (const line of ['> - [ ] a', '> > 1) [ ] a', '- - [ ] a', '   * [ ] a', '10. [ ] a']) {
      expect(planTaskToggle(line, line.indexOf('[')).ok, line).toBe(true);
    }
  });

  it('refuses an offset that is not a marker', () => {
    expect(planTaskToggle('- [ ] a', 3)).toEqual({ ok: false, reason: 'no-marker' });
    expect(planTaskToggle('- [ ] a', 99)).toEqual({ ok: false, reason: 'out-of-range' });
    expect(planTaskToggle('- [ ] a', -1)).toEqual({ ok: false, reason: 'out-of-range' });
    expect(planTaskToggle('- [ ] a', 1.5)).toEqual({ ok: false, reason: 'out-of-range' });
    expect(planTaskToggle('- [y] a', 2)).toEqual({ ok: false, reason: 'no-marker' });
    expect(planTaskToggle('- [ ]a', 2)).toEqual({ ok: false, reason: 'no-marker' });
  });

  it('refuses a marker that is not at the start of a list item', () => {
    expect(planTaskToggle('text [ ] a', 5)).toEqual({ ok: false, reason: 'not-a-list-item' });
    expect(planTaskToggle('-[ ] a', 1)).toEqual({ ok: false, reason: 'not-a-list-item' });
    expect(planTaskToggle('- text [ ] a', 7)).toEqual({ ok: false, reason: 'not-a-list-item' });
    expect(planTaskToggle('x\n[ ] a', 2)).toEqual({ ok: false, reason: 'not-a-list-item' });
  });

  it('refuses when the buffer no longer holds the state the preview showed', () => {
    expect(planTaskToggle('- [x] a', 2, false)).toEqual({ ok: false, reason: 'state-mismatch' });
    expect(planTaskToggle('- [ ] a', 2, true)).toEqual({ ok: false, reason: 'state-mismatch' });
    expect(planTaskToggle('- [x] a', 2, true).ok).toBe(true);
  });

  it('refuses a marker that moved (an edit above shifted the text)', () => {
    expect(planTaskToggle('new line\n- [ ] a', 2).ok).toBe(false);
  });
});

describe('taskMarkerOffset', () => {
  it('finds the [ of the item starting at the bullet', () => {
    expect(taskMarkerOffset('- [ ] a', 0, false)).toBe(2);
    expect(taskMarkerOffset('x\n12. \t[x] a', 2, true)).toBe(7);
  });

  it('is null when the state disagrees or there is no marker', () => {
    expect(taskMarkerOffset('- [ ] a', 0, true)).toBeNull();
    expect(taskMarkerOffset('- a', 0, false)).toBeNull();
    expect(taskMarkerOffset('- [ ] a', 99, false)).toBeNull();
  });
});
