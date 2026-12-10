/**
 * The worker's half of a map block (folio-7aq.9, ADR 0330): the scope root for a ```` ```geojson ```` or
 * ```` ```topojson ```` fence. It holds only the fence text; the page draws it (`map.ts`).
 *
 * ```html
 * <div class="folio-map" data-folio-block="map" data-folio-lang="geojson" data-source-start=".." ..>
 *   <pre class="folio-map-source">{fence text}</pre>
 * </div>
 * ```
 *
 * Built here and checked once against the map scope allowlist (`sanitizeScopedTree`), like every scope root.
 * DOM-free.
 */
import type { Element, Properties } from 'hast';
import { sanitizeScopedTree } from './blockPolicy';
import { MAP_ROOT_CLASS, MAP_SOURCE_CLASS, type MapLanguage } from './mapPolicy';

export function mapScopeRoot(source: string, language: MapLanguage, positions: Properties): Element {
  return sanitizeScopedTree('map', {
    type: 'element',
    tagName: 'div',
    properties: { ...positions, className: [MAP_ROOT_CLASS], dataFolioBlock: 'map', dataFolioLang: language },
    children: [
      {
        type: 'element',
        tagName: 'pre',
        properties: { className: [MAP_SOURCE_CLASS] },
        children: [{ type: 'text', value: source }],
      },
    ],
  });
}
