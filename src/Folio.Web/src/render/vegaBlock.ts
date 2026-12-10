/**
 * The worker's half of a chart block (folio-7aq.8, ADR 0300): the scope root for a ```` ```vega ```` or
 * ```` ```vega-lite ```` fence. It holds only the spec text; the page renders it (`vega.ts`).
 *
 * ```html
 * <div class="folio-vega" data-folio-block="vega" data-folio-lang="vega-lite" data-source-start=".." ..>
 *   <pre class="folio-vega-source">{spec text}</pre>
 * </div>
 * ```
 *
 * Built here and checked once against the vega scope allowlist (`sanitizeScopedTree`), like every scope root.
 * DOM-free.
 */
import type { Element, Properties } from 'hast';
import { sanitizeScopedTree } from './blockPolicy';
import { VEGA_ROOT_CLASS, VEGA_SOURCE_CLASS } from './vegaPolicy';

export function vegaScopeRoot(spec: string, language: 'vega' | 'vega-lite', positions: Properties): Element {
  return sanitizeScopedTree('vega', {
    type: 'element',
    tagName: 'div',
    properties: { ...positions, className: [VEGA_ROOT_CLASS], dataFolioBlock: 'vega', dataFolioLang: language },
    children: [
      {
        type: 'element',
        tagName: 'pre',
        properties: { className: [VEGA_SOURCE_CLASS] },
        children: [{ type: 'text', value: spec }],
      },
    ],
  });
}
