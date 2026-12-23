import type { ContentPolicy } from '../../../src/bridge/protocol';
import type { LightElement, LightNode } from '../../../src/render/blocks';
import { MarkdownRenderer, type RenderResponse } from '../../../src/render/renderer';

export const nb = (cells: unknown[], more: Record<string, unknown> = {}): string =>
  JSON.stringify({ cells, metadata: { language_info: { name: 'python' } }, nbformat: 4, nbformat_minor: 5, ...more }, null, 1);
export const md = (source: string, more: Record<string, unknown> = {}): unknown => ({ cell_type: 'markdown', metadata: {}, source, ...more });
export const code = (source: string, outputs: unknown[] = [], more: Record<string, unknown> = {}): unknown => ({ cell_type: 'code', execution_count: 1, metadata: {}, source, outputs, ...more });
export const shows = (data: Record<string, unknown>, metadata: Record<string, unknown> = {}): unknown => ({ output_type: 'display_data', data, metadata });
export const prints = (text: string | string[], name = 'stdout'): unknown => ({ output_type: 'stream', name, text });

const shared = new MarkdownRenderer();
let id = 0;

export async function render(text: string, policy?: ContentPolicy): Promise<RenderResponse> {
  return shared.renderAsync({ id: ++id, text, baseId: null, format: 'notebook', ...(policy === undefined ? {} : { policy }) });
}

export function all(nodes: readonly (LightNode | undefined)[], fits: (e: LightElement) => boolean): LightElement[] {
  return nodes.flatMap((n) => (n?.t === 'e' ? [...(fits(n) ? [n] : []), ...all(n.children, fits)] : []));
}

export const attr = (e: LightElement | undefined, name: string): string | undefined => e?.attrs.find(([n]) => n === name)?.[1];
export const text = (n: LightNode | undefined): string => (n === undefined ? '' : n.t === 'x' ? n.text : n.children.map(text).join(''));
export const parts = (r: RenderResponse, kind: string): LightElement[] => all(r.blocks.map((b) => b.node), (e) => attr(e, 'data-folio-nb') === kind);
export const tags = (r: RenderResponse, tag: string): LightElement[] => all(r.blocks.map((b) => b.node), (e) => e.tag === tag);
export const whole = (r: RenderResponse): string => r.blocks.map((b) => text(b.node)).join('\n');

/** The start of a PNG of this size: enough for its header. */
export function pngOf(width: number, height: number): string {
  const bytes = Buffer.alloc(33);
  Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 13]).copy(bytes);
  bytes.write('IHDR', 12, 'latin1');
  bytes.writeUInt32BE(width, 16);
  bytes.writeUInt32BE(height, 20);
  bytes.set([8, 6, 0, 0, 0], 24);
  return bytes.toString('base64');
}
