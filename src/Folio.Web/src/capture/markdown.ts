/**
 * The Markdown the capture surface renders (folio-5ct): each block as the construct the editor page's preview drew it from,
 * one per top-level element, written by the Markdown module's own serializer (fences long enough for the text, dollars as
 * the math syntax needs), so the surface runs the preview's own pipeline: worker, sanitizer and page renderers.
 */
import type { Root, RootContent } from 'mdast';
import { serialize } from '../markdown';
import type { CaptureBlock } from './protocol';

/** The mdast node of a block, or null for a kind the surface does not draw. */
function node(block: CaptureBlock): RootContent | null {
  switch (block.kind) {
    case 'math': {
      const tex = block.source.trim();
      if (tex === '') return null;
      return block.display ? { type: 'math', value: tex } : { type: 'paragraph', children: [{ type: 'inlineMath', value: tex }] };
    }
    case 'mermaid':
      return { type: 'code', lang: 'mermaid', value: block.source.replace(/\r?\n$/, '') };
    case 'vega':
      return { type: 'code', lang: block.language === 'vega-lite' ? 'vega-lite' : 'vega', value: block.source.replace(/\r?\n$/, '') };
    case 'map':
      return { type: 'code', lang: block.language === 'topojson' ? 'topojson' : 'geojson', value: block.source.replace(/\r?\n$/, '') };
    default:
      return null;
  }
}

/** The document, and for each block whether it is in it (in order). */
export function blocksToMarkdown(blocks: readonly CaptureBlock[]): { readonly markdown: string; readonly written: readonly boolean[] } {
  const children: RootContent[] = [];
  const written = blocks.map((block) => {
    const n = node(block);
    if (n !== null) children.push(n);
    return n !== null;
  });
  const tree: Root = { type: 'root', children };
  return { markdown: children.length === 0 ? '' : serialize(tree), written };
}
