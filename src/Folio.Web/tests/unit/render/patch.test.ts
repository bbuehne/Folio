// @vitest-environment jsdom
// jsdom, not happy-dom: DOMPurify (which `buildNode` runs, ADR 0230) refuses to sanitize in place under
// happy-dom 21 (its Node.prototype nodeName getter does not report the element name), and DOMPurify's own
// tests run on jsdom.
import { beforeEach, describe, expect, it } from 'vitest';
import type { Block, LightNode } from '../../../src/render/blocks';
import {
  buildNode,
  currentInertDocumentForTest,
  FLUSH_BUILD_MS,
  INERT_DOCUMENT_BLOCKS,
  MIN_SLICE_BLOCKS,
  MissingBlockError,
  type MountedBlock,
  patchBlocks,
  type PatchSlicing,
  type PatchTask,
  startPatch,
} from '../../../src/render/patch';
import { MarkdownRenderer } from '../../../src/render/renderer';
import { NO_CONTENT } from '../../../src/render/urlPolicy';

let root: HTMLElement;
let renderer: MarkdownRenderer;
let mounted: MountedBlock[];
let lastId: number | null;
let nextId: number;

beforeEach(() => {
  document.body.replaceChildren();
  root = document.createElement('article');
  document.body.append(root);
  renderer = new MarkdownRenderer();
  mounted = [];
  lastId = null;
  nextId = 1;
});

/** Renders like the preview does: with the previous result as the base. */
function render(text: string): ReturnType<typeof patchBlocks>['stats'] {
  const id = nextId++;
  const r = renderer.render({ id, text, baseId: lastId });
  const result = patchBlocks(root, mounted, r.blocks);
  mounted = result.mounted;
  lastId = id;
  return result.stats;
}

const elementChildren = (): Element[] => [...root.children];
const starts = (): string[] => [...root.querySelectorAll('[data-source-start]')].map((e) => e.getAttribute('data-source-start') ?? '');

const doc = ['# Title', '', 'First paragraph.', '', '- a', '- b', '', '```js', 'x = 1', '```', '', 'Last paragraph.', ''].join('\n');

describe('patchBlocks', () => {
  it('builds the initial content from the worker blocks', () => {
    const stats = render(doc);
    expect(elementChildren().map((e) => e.tagName.toLowerCase())).toEqual(['h1', 'p', 'ul', 'pre', 'p']);
    expect(root.querySelector('h1')?.id).toBe('user-content-title');
    expect(stats.created).toBe(mounted.length);
    expect(stats.reused).toBe(0);
  });

  it('rebuilds only the edited block and keeps every other node', () => {
    render(doc);
    const before = elementChildren();
    const stats = render(doc.replace('First paragraph.', 'First paragraph, edited.'));
    const after = elementChildren();
    expect(after[1]?.textContent).toBe('First paragraph, edited.');
    expect(after[1]).not.toBe(before[1]);
    for (const i of [0, 2, 3, 4]) expect(after[i]).toBe(before[i]);
    expect(stats.created).toBe(1);
    expect(stats.removed).toBe(1);
  });

  it('re-numbers the source positions of blocks after the edit without rebuilding them', () => {
    render(doc);
    const list = elementChildren()[2];
    render(doc.replace('First paragraph.', 'First\nparagraph.'));
    expect(elementChildren()[2]).toBe(list);
    expect(list?.getAttribute('data-source-start')).toBe('6');
    expect(list?.querySelector('li')?.getAttribute('data-source-start')).toBe('6');
    const fresh = new MarkdownRenderer().render({ id: 1, text: doc.replace('First paragraph.', 'First\nparagraph.'), baseId: null });
    const expected = document.createElement('div');
    for (const b of fresh.blocks) if (b.node !== undefined) expected.append(buildNode(document, b.node));
    expect(starts()).toEqual([...expected.querySelectorAll('[data-source-start]')].map((e) => e.getAttribute('data-source-start') ?? ''));
    expect(root.innerHTML).toBe(expected.innerHTML);
  });

  it('keeps every block when a block is inserted at the top', () => {
    render(doc);
    const before = elementChildren();
    const stats = render(`Intro.\n\n${doc}`);
    const after = elementChildren();
    expect(after).toHaveLength(before.length + 1);
    expect(after.slice(1)).toEqual(before);
    expect(stats.created).toBe(1);
    expect(stats.shifted).toBeGreaterThanOrEqual(before.length);
  });

  it('moves blocks that were reordered instead of rebuilding them', () => {
    render('alpha\n\nbeta\n\ngamma\n');
    const [a, b, c] = elementChildren();
    const stats = render('gamma\n\nalpha\n\nbeta\n');
    expect(elementChildren()).toEqual([c, a, b]);
    expect(stats.created).toBe(0);
  });

  it('clones a block the worker did not send when the page holds one with the same key', () => {
    render('same\n\nother\n');
    const stats = render('same\n\nother\n\nsame\n');
    expect(elementChildren().map((e) => e.textContent)).toEqual(['same', 'other', 'same']);
    // The new paragraph and the newline text node before it both have known keys: copied, not sent.
    expect(stats.created).toBe(0);
    expect(stats.cloned).toBe(2);
    expect(elementChildren()[2]?.getAttribute('data-source-start')).toBe('5');
  });

  it('refuses a block it cannot find and leaves the DOM untouched', () => {
    render('one\n');
    const html = root.innerHTML;
    const missing: Block[] = [{ key: 'nope', line: 1, offset: 0 }];
    expect(() => patchBlocks(root, mounted, missing)).toThrow(MissingBlockError);
    expect(root.innerHTML).toBe(html);
  });

  it('empties the content for an empty document', () => {
    render(doc);
    render('');
    expect(root.childNodes).toHaveLength(0);
  });

  it('matches a from-scratch rendering after a series of edits', () => {
    const steps = [doc, doc.replace('- b', '- b\n- c'), `> quote\n\n${doc}`, doc.replace('# Title', '## Title'), 'x\n'];
    for (const step of steps) {
      render(step);
      const fresh = new MarkdownRenderer().render({ id: 1, text: step, baseId: null });
      const expected = document.createElement('div');
      for (const b of fresh.blocks) if (b.node !== undefined) expected.append(buildNode(document, b.node));
      expect(root.innerHTML).toBe(expected.innerHTML);
    }
  });
});

describe('startPatch: time slicing (folio-8gx.8, ADR 0807)', () => {
  /** A manual event loop: each slice waits for `release()`; the clock advances 1 ms per reading. */
  function slicer(budgetMs = 4): { slicing: PatchSlicing; waiting: () => number; release: () => Promise<void>; drain: (task: PatchTask) => Promise<number> } {
    let clock = 0;
    const queue: (() => void)[] = [];
    const release = async (): Promise<void> => {
      const next = queue.shift();
      if (next === undefined) throw new Error('nothing is waiting');
      next();
      for (let i = 0; i < 5; i++) await Promise.resolve();
    };
    return {
      slicing: { budgetMs, now: () => clock++, yieldToHost: () => new Promise<void>((resolve) => queue.push(resolve)) },
      waiting: () => queue.length,
      release,
      drain: async (task) => {
        let slices = 1;
        const run = { finished: false };
        void task.done.then(() => (run.finished = true));
        while (!run.finished) {
          await release();
          slices++;
        }

        return slices;
      },
    };
  }

  const long = Array.from({ length: 150 }, (_, i) => (i % 10 === 0 ? `## Part ${String(i)}\n` : i % 7 === 0 ? `- item ${String(i)}\n- more\n` : `Paragraph ${String(i)} with *emphasis* and \`code\`.\n`)).join('\n');
  const unsliced = (text: string): string => {
    const other = document.createElement('article');
    patchBlocks(other, [], new MarkdownRenderer().render({ id: 1, text, baseId: null }).blocks);
    return other.innerHTML;
  };

  it('finishes a small patch in its first slice, synchronously, even with a zero budget', () => {
    const { slicing, waiting } = slicer(0);
    const blocks = renderer.render({ id: 1, text: doc, baseId: null }).blocks;
    expect(blocks.length).toBeLessThan(MIN_SLICE_BLOCKS);
    const task = startPatch(root, [], blocks, NO_CONTENT, slicing);
    expect(task.result).toBeDefined();
    expect(waiting()).toBe(0);
    expect(root.innerHTML).toBe(unsliced(doc));
  });

  it('inserts a first render top first across slices and ends with the unsliced DOM', async () => {
    const { slicing, waiting, drain } = slicer();
    const blocks = renderer.render({ id: 1, text: long, baseId: null }).blocks;
    const task = startPatch(root, [], blocks, NO_CONTENT, slicing);
    expect(task.result).toBeUndefined();
    expect(task.progressive).toBe(true);
    expect(waiting()).toBe(1);
    // The first slice's blocks show at once, in order, and are exactly the first blocks of the render.
    const shown = root.childNodes.length;
    expect(shown).toBeGreaterThanOrEqual(MIN_SLICE_BLOCKS);
    expect(shown).toBeLessThan(blocks.length);
    expect(root.firstElementChild?.textContent).toBe('Part 0');
    const slices = await drain(task);
    expect(slices).toBeGreaterThan(3);
    const result = await task.done;
    expect(result?.stats.created).toBe(blocks.length);
    expect(result?.mounted.map((b) => b.node)).toEqual([...root.childNodes]);
    expect(root.innerHTML).toBe(unsliced(long));
  });

  it('inserts the blocks of later slices in batches, not after every slice', async () => {
    const { slicing, release } = slicer();
    const blocks = renderer.render({ id: 1, text: long, baseId: null }).blocks;
    const task = startPatch(root, [], blocks, NO_CONTENT, slicing);
    const counts = [root.childNodes.length];
    const run = { finished: false };
    void task.done.then(() => (run.finished = true));
    while (!run.finished) {
      await release();
      counts.push(root.childNodes.length);
    }

    const changes = counts.filter((n, i) => i > 0 && n !== counts[i - 1]).length;
    expect(changes).toBeGreaterThan(0);
    expect(changes).toBeLessThan(counts.length - 1); // some slices inserted nothing
    expect(FLUSH_BUILD_MS).toBeGreaterThan(slicing.budgetMs);
  });

  it('sizes batches by building time, so slow frames between slices do not shrink them to one slice each (folio-3h5)', async () => {
    // Each yield takes a long time on the clock, as when the page spends that long rendering the last batch (a slow or
    // loaded CPU). With batches counted in wall time every slice then inserted its own few blocks.
    const clock = { now: 0, yields: 0 };
    const slicing: PatchSlicing = {
      budgetMs: 4,
      now: () => clock.now++,
      yieldToHost: () => {
        clock.now += 10_000;
        clock.yields++;
        return Promise.resolve();
      },
    };
    const text = Array.from({ length: 30 }, () => long).join('\n');
    const blocks = renderer.render({ id: 1, text, baseId: null }).blocks;
    const counts: number[] = [];
    const observer = new MutationObserver(() => counts.push(root.childNodes.length));
    observer.observe(root, { childList: true });
    const task = startPatch(root, [], blocks, NO_CONTENT, slicing);
    const result = await task.done;
    await Promise.resolve(); // deliver the last mutation records
    observer.disconnect();

    const slices = clock.yields + 1;
    const insertions = new Set(counts).size;
    expect(slices).toBeGreaterThan(40);
    expect(insertions).toBeGreaterThan(2); // the first slice, at least one batch, the rest
    expect(insertions).toBeLessThan(slices / 4);
    expect(result?.stats.created).toBe(blocks.length);
    expect(root.innerHTML).toBe(unsliced(text));
  });

  it('reports every inserted batch to onInsert, in order, as it inserts it (folio-kwn)', async () => {
    const { slicing, release } = slicer();
    const blocks = renderer.render({ id: 1, text: long, baseId: null }).blocks;
    const batches: Node[][] = [];
    const task = startPatch(root, [], blocks, NO_CONTENT, slicing, undefined, (nodes) => {
      for (const n of nodes) expect(n.parentNode).toBe(root); // already in the page
      batches.push([...nodes]);
    });
    expect(batches.flat()).toEqual([...root.childNodes]);
    const run = { finished: false };
    void task.done.then(() => (run.finished = true));
    while (!run.finished) {
      await release();
      expect(batches.flat()).toEqual([...root.childNodes]); // nothing inserted unreported
    }

    expect(batches.length).toBeGreaterThan(1);
    expect(batches.flat().length).toBe(blocks.length);
  });

  it('does not call onInsert for a patch of a non-empty preview', () => {
    render(long);
    const r = renderer.render({ id: nextId++, text: long.replace('Part 0', 'Part zero'), baseId: lastId });
    let calls = 0;
    startPatch(root, mounted, r.blocks, NO_CONTENT, undefined, undefined, () => calls++);
    expect(calls).toBe(0);
  });

  it('changes a non-empty preview only in the last slice, with the same result as an unsliced patch', async () => {
    render(long);
    const before = root.innerHTML;
    const edited = long.replaceAll('Paragraph', 'Line');
    const { slicing, release } = slicer();
    let applied = 0;
    const r = renderer.render({ id: nextId++, text: edited, baseId: lastId });
    const task = startPatch(root, mounted, r.blocks, NO_CONTENT, slicing, () => {
      applied++;
      expect(root.innerHTML).toBe(before); // read before anything changes
    });
    expect(task.progressive).toBe(false);
    const run = { finished: false };
    void task.done.then(() => (run.finished = true));
    while (!run.finished) {
      expect(root.innerHTML).toBe(before);
      expect(applied).toBe(0);
      await release();
    }

    expect(applied).toBe(1);
    const result = await task.done;
    expect(result?.mounted.map((b) => b.node)).toEqual([...root.childNodes]);
    expect(root.innerHTML).toBe(unsliced(edited));
  });

  it('cancelled during a first render: stops, and reports exactly the blocks it inserted', async () => {
    const { slicing, release, waiting } = slicer();
    const blocks = renderer.render({ id: 1, text: long, baseId: null }).blocks;
    const task = startPatch(root, [], blocks, NO_CONTENT, slicing);
    await release();
    await release();
    const kept = task.cancel();
    expect(kept.map((b) => b.node)).toEqual([...root.childNodes]);
    expect(kept.map((b) => b.key)).toEqual(blocks.slice(0, kept.length).map((b) => b.key));
    const html = root.innerHTML;
    await release(); // the slice that was waiting resumes and does nothing
    expect(await task.done).toBeUndefined();
    expect(waiting()).toBe(0);
    expect(root.innerHTML).toBe(html);
  });

  it('cancelled while building for a non-empty preview: the DOM is untouched', async () => {
    render(long);
    const before = root.innerHTML;
    const original = [...mounted];
    const { slicing, release } = slicer();
    const r = renderer.render({ id: nextId++, text: long.replaceAll('Paragraph', 'Line'), baseId: lastId });
    const task = startPatch(root, mounted, r.blocks, NO_CONTENT, slicing);
    await release();
    expect(task.cancel()).toEqual(original);
    await release();
    expect(await task.done).toBeUndefined();
    expect(root.innerHTML).toBe(before);
  });

  it('refuses a missing block synchronously, before building or inserting anything', () => {
    const { slicing } = slicer(0);
    const blocks: Block[] = [...renderer.render({ id: 1, text: long, baseId: null }).blocks, { key: 'nope', line: 1, offset: 0 }];
    expect(() => startPatch(root, [], blocks, NO_CONTENT, slicing)).toThrow(MissingBlockError);
    expect(root.childNodes).toHaveLength(0);
  });
});

describe('buildNode', () => {
  const el = (tag: string, attrs: [string, string][], children: LightNode[] = []): LightNode => ({ t: 'e', tag, attrs, children });

  it('never creates script-capable elements or handlers', () => {
    const node = buildNode(document, el('div', [], [el('script', [], [{ t: 'x', text: 'alert(1)' }]), el('iframe', [['src', 'https://x.test']])])) as Element;
    expect(node.querySelector('script, iframe')).toBeNull();
    expect(node.textContent).toBe('alert(1)');
  });

  // folio-7aq.5 (ADR 0230, 0231): `style` is now allowed through the style filter (SPEC 4.1 colored text);
  // handlers and unsafe URLs are still dropped, and image sources follow the content policy.
  it('drops on* handlers and unsafe URLs and keeps only filtered style', () => {
    const a = buildNode(document, el('a', [['href', 'javascript:alert(1)'], ['onclick', 'x()'], ['style', 'color:red'], ['title', 't']])) as Element;
    expect(a.getAttributeNames().sort()).toEqual(['style', 'title']);
    expect(a.getAttribute('style')).toBe('color: red');
    const remoteCss = buildNode(document, el('span', [['style', 'background:url(https://x.test/a.png)']])) as Element;
    expect(remoteCss.getAttribute('style')).toBeNull();
    const ok = buildNode(document, el('a', [['href', 'https://x.test']])) as Element;
    expect(ok.getAttribute('href')).toBe('https://x.test');
    const img = buildNode(document, el('img', [['src', 'https://x.test/i.png'], ['alt', 'a']])) as Element;
    expect(img.getAttribute('src')).toBeNull();
    const allowed = buildNode(document, el('img', [['src', 'https://x.test/i.png']]), { remoteAllowed: true }) as Element;
    expect(allowed.getAttribute('src')).toBe('https://x.test/i.png');
    const inline = buildNode(document, el('img', [['src', 'data:image/png;base64,AA']])) as Element;
    expect(inline.getAttribute('src')).toBe('data:image/png;base64,AA');
  });
});

describe('inert document rotation (folio-8gx.1, ADR 0802)', () => {
  // DOMPurify leaves a NodeIterator registered on the inert document per sanitize; Chromium walks all of them for
  // every node adopted out of it, so one document for the page's lifetime made a first render quadratic in blocks.
  it('builds at most INERT_DOCUMENT_BLOCKS blocks in one inert document, then starts a new one', () => {
    const light: LightNode = { t: 'e', tag: 'p', attrs: [], children: [{ t: 'x', text: 'x' }] };
    const documents = new Set<Document>();
    const total = INERT_DOCUMENT_BLOCKS * 3 + 1;
    for (let i = 0; i < total; i++) {
      const node = buildNode(document, light);
      expect(node.ownerDocument).toBe(document);
      const inert = currentInertDocumentForTest();
      expect(inert).toBeDefined();
      expect(inert).not.toBe(document);
      documents.add(inert as Document);
    }

    expect(documents.size).toBeGreaterThanOrEqual(3);
    expect(documents.size).toBeLessThanOrEqual(5);
  });
});
