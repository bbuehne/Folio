/**
 * The page side of the find commands (folio-6ov, ADR 0824): the `editor.action` text the host writes
 * (`DocumentFind.ToEditorAction`) and the choice between Monaco's find widget and the rendered view's find bar.
 */
import { describe, expect, it } from 'vitest';
import type { ViewMode } from '../../../src/bridge/protocol';
import { FindRouter, parseFindAction, resolvePane, type EditorFindTarget, type PreviewFindTarget } from '../../../src/find/findCommands';

describe('parseFindAction', () => {
  it('reads the verb, the pane and the query as written', () => {
    expect(parseFindAction('find:')).toEqual({ verb: 'find', pane: undefined, query: undefined });
    expect(parseFindAction('findNext:preview')).toEqual({ verb: 'findNext', pane: 'preview', query: undefined });
    expect(parseFindAction('findPrevious:editor')).toEqual({ verb: 'findPrevious', pane: 'editor', query: undefined });
    expect(parseFindAction('replace:editor:a:b c')).toEqual({ verb: 'replace', pane: 'editor', query: 'a:b c' });
    expect(parseFindAction('find::')).toEqual({ verb: 'find', pane: undefined, query: '' });
  });

  it('is not a find action otherwise', () => {
    expect(parseFindAction('formatTable')).toBeUndefined();
    expect(parseFindAction('revealFragment:intro')).toBeUndefined();
    expect(parseFindAction('find')).toBeUndefined();
    expect(parseFindAction('find:outline')).toBeUndefined();
  });
});

describe('resolvePane', () => {
  const run = (verb: 'find' | 'replace', mode: ViewMode, pane?: 'editor' | 'preview', last?: 'editor' | 'preview', diff = false) =>
    resolvePane({ verb, pane, query: undefined }, mode, diff, last);

  it('follows the view mode outside Split', () => {
    expect(run('find', 'raw', 'preview')).toBe('editor');
    expect(run('find', 'rendered', 'editor')).toBe('preview');
  });

  it('in Split takes the pane the host named, else where the keyboard was last, else the editor', () => {
    expect(run('find', 'split', 'preview', 'editor')).toBe('preview');
    expect(run('find', 'split', undefined, 'preview')).toBe('preview');
    expect(run('find', 'split')).toBe('editor');
  });

  it('always replaces in the editor, and an open diff is the editor', () => {
    expect(run('replace', 'split', 'preview', 'preview')).toBe('editor');
    expect(run('find', 'split', 'preview', 'preview', true)).toBe('editor');
  });
});

describe('FindRouter', () => {
  function setup(mode: ViewMode) {
    const calls: string[] = [];
    const editor: EditorFindTarget = {
      find: (q) => calls.push(`editor.find ${String(q)}`),
      step: (forward, q) => calls.push(`editor.step ${String(forward)} ${String(q)}`),
      replace: (q) => calls.push(`editor.replace ${String(q)}`),
    };
    const preview: PreviewFindTarget & { open: boolean; query: string } = {
      open: false,
      query: '',
      show: (q) => calls.push(`preview.show ${String(q)}`),
      step: (forward, q) => calls.push(`preview.step ${String(forward)} ${String(q)}`),
    };
    const router = new FindRouter({ mode: () => mode, diffOpen: () => false, editor, preview });
    return { calls, router, preview };
  }

  it('runs each verb on the resolved pane and remembers it', () => {
    const { calls, router } = setup('split');
    router.noteFocus('preview');
    expect(router.run({ verb: 'find', pane: undefined, query: undefined })).toBe('preview');
    router.run({ verb: 'findNext', pane: undefined, query: undefined });
    router.run({ verb: 'findPrevious', pane: 'editor', query: 'x' });
    expect(router.lastPane).toBe('editor');
    router.run({ verb: 'findNext', pane: undefined, query: undefined });
    expect(calls).toEqual(['preview.show undefined', 'preview.step true undefined', 'editor.step false x', 'editor.step true undefined']);
  });

  it('seeds Replace with the find bar query when the bar is open', () => {
    const { calls, router, preview } = setup('split');
    preview.open = true;
    preview.query = 'needle';
    router.run({ verb: 'replace', pane: 'editor', query: undefined });
    router.run({ verb: 'replace', pane: 'editor', query: 'given' });
    preview.open = false;
    router.run({ verb: 'replace', pane: undefined, query: undefined });
    expect(calls).toEqual(['editor.replace needle', 'editor.replace given', 'editor.replace undefined']);
  });
});
