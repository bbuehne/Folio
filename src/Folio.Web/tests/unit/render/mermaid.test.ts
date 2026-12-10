// @vitest-environment jsdom
// The Mermaid page renderer (folio-7aq.7, ADR 0290, 0293) with a fake Mermaid: one render at a time, cache by
// palette and source, errors as the host's error box, re-render on a theme change, and the host's bookkeeping.
// Real Mermaid is exercised in Edge (tests/e2e/mermaid.spec.ts). jsdom: DOMPurify needs it.
import { afterEach, describe, expect, it } from 'vitest';
import { AsyncBlockHost } from '../../../src/render/asyncBlockHost';
import { type MermaidApi, MermaidBlocks } from '../../../src/render/mermaid';

interface Fake extends MermaidApi {
  readonly configs: Record<string, unknown>[];
  readonly ids: string[];
  maxActive: number;
}

function fakeMermaid(delayMs = 5): Fake {
  let active = 0;
  let current: Record<string, unknown> = {};
  const fake: Fake = {
    configs: [],
    ids: [],
    maxActive: 0,
    initialize(config) {
      current = config;
      fake.configs.push(config);
    },
    async render(id, text, container) {
      active++;
      fake.maxActive = Math.max(fake.maxActive, active);
      fake.ids.push(id);
      // Mermaid draws in the container it is given (or the body): never in the preview.
      container?.appendChild(document.createElement('div'));
      const colour = (current['themeVariables'] as Record<string, string>)['primaryTextColor'] ?? '';
      await new Promise((r) => setTimeout(r, delayMs));
      active--;
      if (text.includes('bad')) throw new Error(`Parse error on line 2: ${text}`);
      const label = text.replace(/[<&>]/g, (c) => `&#${String(c.charCodeAt(0))};`);
      return { svg: `<svg id="${id}" xmlns="http://www.w3.org/2000/svg" onload="window.__pwned=1"><g id="n1" class="node"><text fill="${colour}">${label}</text></g><style>#${id} .node{fill:${colour}}</style></svg>` };
    },
  };
  return fake;
}

function block(source: string): HTMLElement {
  const el = document.createElement('div');
  el.className = 'folio-mermaid';
  el.setAttribute('data-folio-block', 'mermaid');
  const pre = document.createElement('pre');
  pre.className = 'folio-mermaid-source';
  const code = document.createElement('code');
  code.className = 'language-mermaid';
  code.textContent = source;
  pre.appendChild(code);
  el.appendChild(pre);
  return el;
}

function page(...sources: string[]): HTMLElement {
  const root = document.createElement('div');
  for (const s of sources) root.appendChild(block(s));
  document.body.appendChild(root);
  return root;
}

afterEach(() => {
  document.body.replaceChildren();
  document.documentElement.removeAttribute('data-folio-theme');
});

describe('MermaidBlocks', () => {
  it('renders several diagrams, one at a time, each with its own id', async () => {
    const fake = fakeMermaid();
    const blocks = new MermaidBlocks({ load: () => Promise.resolve(fake) });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()] });
    const root = page('flowchart TD\nA-->B', 'flowchart TD\nC-->D', 'sequenceDiagram\nA->>B: x');
    const result = await host.run(root);
    expect(result).toEqual({ blocks: 3, errors: 0 });
    expect(fake.maxActive).toBe(1);
    expect(new Set(fake.ids).size).toBe(3);
    for (const id of fake.ids) expect(id).toMatch(/^user-content-mermaid-[a-z0-9]+$/);
    const diagrams = root.querySelectorAll('.folio-mermaid > .folio-mermaid-diagram > svg');
    expect(diagrams.length).toBe(3);
    for (const el of root.querySelectorAll('.folio-mermaid')) expect(el.getAttribute('data-folio-block-state')).toBe('done');
    // Sanitized on the way: no handler, ids prefixed into the diagram.
    expect(root.querySelector('[onload]')).toBeNull();
    expect(root.querySelector('[id="n1"]')).toBeNull();
    expect(root.querySelectorAll('[id$="--n1"]').length).toBe(3);
    // Every render used Folio's fixed configuration.
    for (const config of fake.configs) {
      expect(config['securityLevel']).toBe('strict');
      expect(config['htmlLabels']).toBe(false);
    }

    // The work element Mermaid draws in is outside the preview and emptied after each render.
    const work = document.querySelector('.folio-mermaid-work');
    expect(work?.getAttribute('aria-hidden')).toBe('true');
    expect(work?.childElementCount).toBe(0);
    expect(root.contains(work ?? null)).toBe(false);
  });

  it('caches by source (and palette): the same diagram twice renders once', async () => {
    const fake = fakeMermaid();
    const blocks = new MermaidBlocks({ load: () => Promise.resolve(fake) });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()] });
    await host.run(page('flowchart TD\nA-->B', 'flowchart TD\nA-->B'));
    expect(blocks.renders).toBe(1);
    await host.run(page('flowchart TD\nA-->B'));
    expect(blocks.renders).toBe(1);
    expect(blocks.cacheSize).toBe(1);
    await host.run(page('flowchart TD\nA-->C'));
    expect(blocks.renders).toBe(2);
  });

  it('shows a syntax error in the error box, counts it, caches it, and the other diagrams render', async () => {
    const fake = fakeMermaid();
    const blocks = new MermaidBlocks({ load: () => Promise.resolve(fake) });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()] });
    const root = page('flowchart TD\nA-->B', 'flowchart TD\nbad <img src=x onerror=alert(1)>');
    expect(await host.run(root)).toEqual({ blocks: 2, errors: 1 });
    const [ok, broken] = [...root.querySelectorAll<HTMLElement>('.folio-mermaid')];
    expect(ok?.querySelector('svg')).not.toBeNull();
    expect(broken?.getAttribute('data-folio-block-state')).toBe('error');
    expect(broken?.classList.contains('folio-block-error')).toBe(true);
    expect(broken?.textContent).toContain('Mermaid error');
    expect(broken?.textContent).toContain('Parse error on line 2');
    expect(broken?.querySelector('img, svg, pre')).toBeNull();
    // A copy of the error box (patch.ts clones duplicates) is counted again; Mermaid is not asked again.
    const copy = broken?.cloneNode(true) as HTMLElement;
    const again = document.createElement('div');
    again.appendChild(copy);
    expect(await host.run(again)).toEqual({ blocks: 1, errors: 1 });
    await host.run(page('flowchart TD\nbad <img src=x onerror=alert(1)>'));
    expect(blocks.renders).toBe(2);
  });

  it('refuses directives that loosen security before Mermaid sees the text', async () => {
    const fake = fakeMermaid();
    const blocks = new MermaidBlocks({ load: () => Promise.resolve(fake) });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()] });
    await host.run(page('%%{init: {"securityLevel": "loose", "htmlLabels": true}}%%\nflowchart TD\nA-->B'));
    expect(fake.configs.at(-1)?.['securityLevel']).toBe('strict');
    expect(fake.configs.at(-1)?.['htmlLabels']).toBe(false);
    expect(document.querySelector('text')?.textContent).not.toContain('%%{');
  });

  it('draws finished diagrams again after a theme change, with no stale colour left', async () => {
    const fake = fakeMermaid();
    const blocks = new MermaidBlocks({ load: () => Promise.resolve(fake) });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()] });
    document.documentElement.setAttribute('data-folio-theme', 'light');
    const root = page('flowchart TD\nA-->B', 'flowchart TD\nbad');
    await host.run(root);
    const lightCss = root.querySelector('style')?.textContent ?? '';
    const lightFill = root.querySelector('text')?.getAttribute('fill') ?? '';
    document.documentElement.setAttribute('data-folio-theme', 'dark');
    const result = await host.rerenderThemed(root);
    expect(result).toEqual({ blocks: 1, errors: 0 }); // the error box is left alone
    expect(root.querySelectorAll('.folio-mermaid-diagram').length).toBe(1);
    const darkCss = root.querySelector('style')?.textContent ?? '';
    const darkFill = root.querySelector('text')?.getAttribute('fill') ?? '';
    expect(darkFill).not.toBe(lightFill);
    expect(darkCss).not.toBe(lightCss);
    expect(root.innerHTML).not.toContain(lightFill);
    // Back to light: from the cache, same output as before.
    document.documentElement.setAttribute('data-folio-theme', 'light');
    const renders = blocks.renders;
    await host.rerenderThemed(root);
    expect(blocks.renders).toBe(renders);
    expect(root.querySelector('text')?.getAttribute('fill')).toBe(lightFill);
  });

  it('a load failure is an error, not cached: the next diagram tries again', async () => {
    let attempts = 0;
    const fake = fakeMermaid();
    const blocks = new MermaidBlocks({
      load: () => {
        attempts++;
        return attempts === 1 ? Promise.reject(new Error('chunk missing')) : Promise.resolve(fake);
      },
    });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()] });
    const first = page('flowchart TD\nA-->B');
    expect(await host.run(first)).toEqual({ blocks: 1, errors: 1 });
    expect(first.textContent).toContain('Mermaid could not be loaded: chunk missing');
    expect(await host.run(page('flowchart TD\nA-->B'))).toEqual({ blocks: 1, errors: 0 });
  });

  it('times out through the host and ignores the late result', async () => {
    const slow = fakeMermaid(200);
    const blocks = new MermaidBlocks({ load: () => Promise.resolve(slow) });
    const host = new AsyncBlockHost({ renderers: [blocks.renderer()], timeoutMs: 20 });
    const root = page('flowchart TD\nA-->B');
    expect(await host.run(root)).toEqual({ blocks: 1, errors: 1 });
    await new Promise((r) => setTimeout(r, 300));
    const el = root.querySelector('.folio-mermaid');
    expect(el?.getAttribute('data-folio-block-state')).toBe('error');
    expect(el?.querySelector('svg')).toBeNull();
  });
});
