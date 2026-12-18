import { describe, expect, it } from 'vitest';
import type { ViewMode } from '../../../src/bridge/protocol';
import type { OutlineEntry } from '../../../src/outline/extract';
import { navigateToEntry } from '../../../src/outline/navigate';

const entry: OutlineEntry = { depth: 2, level: 1, text: 'Two', line: 12, column: 3 };

function run(mode: ViewMode, kind: 'markdown' | 'html' | 'latex', index = 4): string[] {
  const calls: string[] = [];
  navigateToEntry(entry, index, kind, {
    mode: () => mode,
    editor: {
      reveal: (l, c) => calls.push(`editor.reveal(${String(l)},${String(c)})`),
      scrollToLine: (l, o) => calls.push(`editor.scrollToLine(${String(l)},${String(o)})`),
    },
    preview: {
      revealLine: (l) => {
        calls.push(`preview.revealLine(${String(l)})`);
        return true;
      },
    },
    revealHtmlPreview: (i, l) => calls.push(`host.revealPreview(${String(i)},${String(l)})`),
  });
  return calls;
}

describe('outline navigation', () => {
  it('Markdown, Raw: only the editor moves', () => {
    expect(run('raw', 'markdown')).toEqual(['editor.reveal(12,3)', 'editor.scrollToLine(12,0)']);
  });

  it('Markdown, Rendered: only the preview moves', () => {
    expect(run('rendered', 'markdown')).toEqual(['preview.revealLine(12)']);
  });

  it('Markdown, Split: the editor first, then the preview', () => {
    expect(run('split', 'markdown')).toEqual(['editor.reveal(12,3)', 'editor.scrollToLine(12,0)', 'preview.revealLine(12)']);
  });

  it('HTML: the editor moves and the host is asked to scroll the isolated view to the heading by its position (folio-y2u.7)', () => {
    // The page of an HTML tab is always in Raw (ADR 0406); the host decides whether its rendered view is shown.
    for (const mode of ['raw', 'rendered', 'split'] as const) {
      expect(run(mode, 'html')).toEqual(['editor.reveal(12,3)', 'editor.scrollToLine(12,0)', 'host.revealPreview(4,12)']);
    }
    expect(run('raw', 'html', 0)).toContain('host.revealPreview(0,12)');
  });

  it('LaTeX moves the editor only, in every mode, and never asks the host (PDF navigation needs SyncTeX, folio-7kw.5)', () => {
    for (const mode of ['raw', 'rendered', 'split'] as const) {
      expect(run(mode, 'latex')).toEqual(['editor.reveal(12,3)', 'editor.scrollToLine(12,0)']);
    }
  });

  it('Markdown never asks the host, and a bad index is not sent', () => {
    for (const mode of ['raw', 'rendered', 'split'] as const) expect(run(mode, 'markdown').some((c) => c.startsWith('host.'))).toBe(false);
    expect(run('split', 'html', -1)).toEqual(['editor.reveal(12,3)', 'editor.scrollToLine(12,0)']);
    expect(run('split', 'html', Number.NaN)).toEqual(['editor.reveal(12,3)', 'editor.scrollToLine(12,0)']);
    expect(run('split', 'html', 1.5)).toEqual(['editor.reveal(12,3)', 'editor.scrollToLine(12,0)']);
  });
});
