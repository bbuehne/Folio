import { describe, expect, it } from 'vitest';
import type { ViewMode } from '../../../src/bridge/protocol';
import type { OutlineEntry } from '../../../src/outline/extract';
import { navigateToEntry } from '../../../src/outline/navigate';

const entry: OutlineEntry = { depth: 2, level: 1, text: 'Two', line: 12, column: 3 };

function run(mode: ViewMode, kind: 'markdown' | 'html'): string[] {
  const calls: string[] = [];
  navigateToEntry(entry, kind, {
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

  it('HTML: the editor moves in every mode and this page never scrolls a preview', () => {
    for (const mode of ['raw', 'rendered', 'split'] as const) {
      expect(run(mode, 'html')).toEqual(['editor.reveal(12,3)', 'editor.scrollToLine(12,0)']);
    }
  });
});
