/**
 * The render worker's answer in parts (folio-3h5, ADR 0807 fourth addendum). DOM-free; runs in the worker and on the page.
 *
 * The page deserializes a worker message in the task that delivers it. Sent as one message, the answer for the 1.5 MiB
 * e2e document was deserialized in the same task as the patch's first slice: 105 to 109 ms with the CPU throttled 4x,
 * 270 to 311 ms in 8x bursts (Long Animation Frames, `Worker.onmessage`). The worker now sends the blocks in parts of at most
 * {@link PART_CHARS} serialized characters each (measured by the length the block key records), then the rest of the
 * answer; the page puts them together. Every part is its own task, so input, frames and host messages run between them.
 * A document whose blocks serialize to less than {@link PART_CHARS} (Markdown of up to about 64 KiB) is still one message.
 */
import { type Block, keyLength } from './blocks';
import type { RenderResponse } from './renderer';

/**
 * Serialized characters (the fingerprint's length, `blocks.ts`) per part. The e2e document (1.5 MiB, 11,535 blocks,
 * 2.8 million characters) is 22 messages; `structuredClone` of all of them (serializing and deserializing) took 64 ms in
 * Node on the development machine, about 3 ms a part, so even a tenfold slowdown leaves a part far under the e2e spec's
 * 400 ms long-task limit. 4.8 MiB is 68 messages.
 */
export const PART_CHARS = 128 * 1024;

/** Blocks of answer `id`, in order; more follow. */
export interface RenderPart {
  readonly part: 'blocks';
  readonly id: number;
  readonly blocks: readonly Block[];
}

/** The end of answer `id`: the answer, with the blocks not sent in a part before it. */
export interface RenderEnd {
  readonly part: 'end';
  readonly response: RenderResponse;
}

export type RenderMessage = RenderPart | RenderEnd;

/** How much a block weighs in a message: its serialized length when it carries a node, else its key's. */
export function blockWeight(block: Block): number {
  return block.node === undefined ? block.key.length : Math.max(block.key.length, keyLength(block.key));
}

/** The messages that carry `response`: parts of at most `maxChars` (a block heavier than that is a part alone), then the end. */
export function toMessages(response: RenderResponse, maxChars: number = PART_CHARS): RenderMessage[] {
  const messages: RenderMessage[] = [];
  let part: Block[] = [];
  let chars = 0;
  for (const block of response.blocks) {
    const weight = blockWeight(block);
    if (part.length > 0 && chars + weight > maxChars) {
      messages.push({ part: 'blocks', id: response.id, blocks: part });
      part = [];
      chars = 0;
    }

    part.push(block);
    chars += weight;
  }

  // The last part travels with the end: an answer that fits in one part is one message, as before.
  messages.push({ part: 'end', response: { ...response, blocks: part } });
  return messages;
}

/** Puts answers together on the page from their messages, which arrive in the order they were sent. */
export class ResponseAssembler {
  readonly #parts = new Map<number, Block[][]>();

  /** Takes one message; returns the whole answer when it was the end, else undefined. */
  add(message: RenderMessage): RenderResponse | undefined {
    if (message.part === 'blocks') {
      const list = this.#parts.get(message.id);
      if (list === undefined) this.#parts.set(message.id, [message.blocks as Block[]]);
      else list.push(message.blocks as Block[]);
      return undefined;
    }

    const { response } = message;
    const earlier = this.#parts.get(response.id);
    this.#parts.delete(response.id);
    if (earlier === undefined) return response;
    return { ...response, blocks: ([] as Block[]).concat(...earlier, response.blocks) };
  }

  /** Forgets every partial answer (the worker failed or was stopped). */
  clear(): void {
    this.#parts.clear();
  }
}
