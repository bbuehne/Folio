// @vitest-environment jsdom
// The Gantt axis clean-up (folio-124, ADR 0391).
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { dedupeGanttAxisTicks } from '../../../src/render/mermaidGantt';

const SVG_NS = 'http://www.w3.org/2000/svg';

function axis(labels: string[], className = 'grid'): SVGSVGElement {
  const svg = document.createElementNS(SVG_NS, 'svg');
  const g = document.createElementNS(SVG_NS, 'g');
  g.setAttribute('class', className);
  labels.forEach((l, i) => {
    const tick = document.createElementNS(SVG_NS, 'g');
    tick.setAttribute('class', 'tick');
    tick.setAttribute('transform', `translate(${String(i * 10)},0)`);
    tick.appendChild(document.createElementNS(SVG_NS, 'line'));
    const text = document.createElementNS(SVG_NS, 'text');
    text.textContent = l;
    tick.appendChild(text);
    g.appendChild(tick);
  });
  svg.appendChild(g);
  return svg;
}

const labelsOf = (svg: Element): string[] => [...svg.querySelectorAll('g.tick text')].map((t) => t.textContent);

describe('dedupeGanttAxisTicks', () => {
  it('keeps the first tick of each run of equal labels (12-hour ticks, date-only labels)', () => {
    const svg = axis(['2026-12-01', '2026-12-01', '2026-12-02', '2026-12-02', '2026-12-03', '2026-12-03']);
    expect(dedupeGanttAxisTicks(svg)).toBe(3);
    expect(labelsOf(svg)).toEqual(['2026-12-01', '2026-12-02', '2026-12-03']);
    expect(svg.querySelectorAll('g.tick line')).toHaveLength(3);
    // the first of each run stays: its position is the start of the day
    expect([...svg.querySelectorAll('g.tick')].map((t) => t.getAttribute('transform'))).toEqual(['translate(0,0)', 'translate(20,0)', 'translate(40,0)']);
  });

  it('leaves distinct labels, and equal labels that are not neighbours, alone', () => {
    const svg = axis(['00:00', '12:00', '00:00', '12:00']);
    expect(dedupeGanttAxisTicks(svg)).toBe(0);
    expect(labelsOf(svg)).toEqual(['00:00', '12:00', '00:00', '12:00']);
  });

  it('works on every axis (top and bottom)', () => {
    const svg = axis(['a', 'a', 'b']);
    const top = axis(['x', 'x', 'x']).firstElementChild;
    if (top === null) throw new Error('no axis');
    svg.appendChild(top);
    expect(dedupeGanttAxisTicks(svg)).toBe(3);
    expect(labelsOf(svg)).toEqual(['a', 'b', 'x']);
  });

  it('does nothing outside a grid axis', () => {
    const svg = axis(['a', 'a'], 'other');
    expect(dedupeGanttAxisTicks(svg)).toBe(0);
  });

  it('leaves the recorded multi-week gantt unchanged', () => {
    const text = readFileSync(resolve(import.meta.dirname, 'mermaid-recorded', 'gantt.svg'), 'utf8');
    const doc = new DOMParser().parseFromString(`<body>${text}</body>`, 'text/html');
    const svg = doc.body.firstElementChild;
    if (svg === null) throw new Error('no svg');
    expect(dedupeGanttAxisTicks(svg)).toBe(0);
  });
});
