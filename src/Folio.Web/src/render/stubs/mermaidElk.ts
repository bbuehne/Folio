/**
 * Stands in for `elkjs` inside Mermaid's bundle (folio-7aq.7, ADR 0295). elkjs is licensed EPL-2.0 OR
 * GPL-3.0-or-later, neither of which is on Folio's license allowlist, so the ELK layout engine is not bundled.
 * Folio sets `layout: 'dagre'` and drops `layout: elk` from documents (mermaidConfig.ts); a diagram that still
 * reaches ELK (the `flowchart-elk` keyword) shows this error. vite.config.ts maps Mermaid's elkjs import here.
 * Mermaid calls `new ELK()` then `elk.layout(graph)`.
 */
export default class ElkUnavailable {
  layout(): Promise<never> {
    return Promise.reject(new Error('The ELK layout is not included in Folio (its license is not on the allowlist); remove "layout: elk" or "flowchart-elk" to use the default layout.'));
  }
}
