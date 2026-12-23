/**
 * The XSS corpus (tests/unit/render/xssCorpus.ts) in real Edge (folio-7aq.5, ADR 0230): each case is opened
 * as a document in the built page; nothing may run (`window.__pwned`, `body[data-pwned]`), the page may
 * not navigate or open frames or windows, no non-app request may be made, and the shown DOM must pass the
 * same structural checks as the unit tests. Handlers are provoked by hovering, focusing and clicking every
 * element of the preview.
 */
import { expect, test } from '@playwright/test';
import type { ContentPolicy, DocOpenPayload } from '../../src/bridge/protocol';
import { XSS_CORPUS } from '../unit/render/xssCorpus';
import { isOwnAttribute, NOTEBOOK_XSS_CORPUS } from '../unit/render/xssCorpusNotebook';
import { violations, type CheckedElement } from '../unit/render/xssChecks';
import { openEditorPage, waitRendered } from './harness';

const POLICY: ContentPolicy = { resourceBase: 'https://doc-0123456789abcdef.folio.invalid/', remoteAllowed: false };

interface Case {
  readonly name: string;
  readonly content: string;
}

const CORPORA: readonly (readonly [string, string, readonly Case[]])[] = [
  ['XSS corpus', 'markdown', XSS_CORPUS.map((c) => ({ name: c.name, content: c.markdown }))],
  ['corpus of hostile notebooks', 'ipynb', NOTEBOOK_XSS_CORPUS.map((c) => ({ name: c.name, content: c.notebook }))], // ADR 0875
];

for (const [title, languageId, cases] of CORPORA) test(`no case of the ${title} runs, navigates, loads or survives in the shown DOM`, async ({ page, context }) => {
  test.setTimeout(180_000);
  const env = await openEditorPage(page, { answers: { 'link.open': { result: { opened: false, outcome: 'refused' } } } });
  const url = page.url();
  const popups: string[] = [];
  context.on('page', (p) => popups.push(p.url()));
  const failures: string[] = [];

  let seq = 0;
  for (const c of cases) {
    seq++;
    const payload: DocOpenPayload = {
      docId: `d${String(seq)}`, displayName: 'xss', languageId, newLineEol: 'lf', content: c.content, version: 1, readOnly: false, contentPolicy: POLICY,
    };
    await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
    await page.evaluate((d) => window.__folioHost.emit('view.setMode', { docId: d, mode: 'rendered' }), payload.docId);
    await waitRendered(page, seq);

    const shown = await page.evaluate(() => {
      const content = document.querySelector('#folio-preview .folio-markdown');
      if (content === null) return [];
      // The code toolbar (`.folio-code-tools`, pageBlocks.ts) is app UI the page adds to a code block after
      // sanitizing it, not document content: not clicked (Copy would write the clipboard) and not checked.
      // `data-folio-block-state` and `data-folio-page-error` are the page's own bookkeeping on a block (asyncBlockHost.ts).
      for (const tools of content.querySelectorAll('.folio-code-tools')) tools.remove();
      // The inline error box's title (`.folio-block-error-title`, asyncBlockHost.ts) is app-built text, not document content.
      for (const title of content.querySelectorAll('.folio-block-error-title')) title.remove();
      for (const block of content.querySelectorAll('[data-folio-block-state]')) block.removeAttribute('data-folio-block-state');
      // The spec of a chart that could not load its data, kept on the error box the page built (vega.ts); a document's own is never there.
      for (const block of content.querySelectorAll('.folio-vega[data-folio-page-error]')) block.removeAttribute('data-folio-vega-spec');
      for (const block of content.querySelectorAll('[data-folio-page-error]')) block.removeAttribute('data-folio-page-error'); // the host's own marker on an error box it built
      for (const el of content.querySelectorAll('*')) {
        for (const type of ['mouseover', 'mouseenter', 'focus', 'focusin', 'animationstart', 'toggle']) el.dispatchEvent(new Event(type, { bubbles: true }));
        if (el instanceof HTMLElement) {
          el.focus();
          el.click();
        }
      }

      const convert = (el: Element): CheckedElement => ({
        tag: el.tagName.toLowerCase(),
        attrs: el.getAttributeNames().map((n) => [n, el.getAttribute(n) ?? ''] as const),
        children: [...el.children].map(convert),
      });
      return [...content.children].map(convert);
    });

    const own = (el: CheckedElement): CheckedElement => ({ ...el, attrs: el.attrs.filter(([n, v]) => !isOwnAttribute(n, v)), children: el.children.map(own) });
    for (const v of violations(languageId === 'ipynb' ? shown.map(own) : shown, POLICY)) failures.push(`${c.name}: ${v}`);
  }

  // Let any timer or late handler fire before the verdict (a turn of the event loop, then a frame).
  await page.evaluate(() => new Promise((r) => setTimeout(() => requestAnimationFrame(r), 50)));
  const pwned = await page.evaluate(() => (Reflect.get(window, '__pwned') as unknown) ?? document.body.dataset['pwned'] ?? null);
  expect(pwned).toBeNull();
  expect(failures).toEqual([]);
  expect(page.url()).toBe(url);
  expect(page.frames()).toHaveLength(1);
  expect(popups).toEqual([]);
  // A relative `src` (`<img src=x>`) is a file of the document's folder: requested there (the real host
  // answers 404 for a missing file); nothing else may be requested.
  expect(env.blocked.filter((u) => !u.startsWith(POLICY.resourceBase ?? '\0'))).toEqual([]);
  expect(env.served).toEqual([]);
});
