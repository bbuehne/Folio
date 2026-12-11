/**
 * The print rules of the exported document in Edge (folio-u6y.1, ADR 0610).
 *
 * Export to PDF and Print lay the self-contained export document out (ADR 0611), so its `@media print` rules decide what
 * the pages look like. The document is made by the page's real `export.html` (as in export.spec.ts) and loaded into a fresh
 * page that is offline; then
 *
 * - on screen it keeps its preview layout (the print rules must not leak: a 980 px column, a scrolling table, a scrolling
 *   code block);
 * - in print media the column fills the page, nothing scrolls, code wraps, tables are tables with a repeating head, and units
 *   that must not be cut say so;
 * - Edge's own PDF printing of that document (the same engine as WebView2's `PrintToPdf`) gives a PDF with the pages the
 *   content needs, and a long code line is wrapped inside the page instead of being cut off.
 */
import { expect, test, type Page } from '@playwright/test';
import type { DocOpenPayload, ExportHtmlResult } from '../../src/bridge/protocol';
import { openEditorPage, type HostMessage } from './harness';

const LONG_LINE = `const veryLongIdentifier = '${'abcdefghij'.repeat(40)}';`;

const DOCUMENT = [
  '# Print check',
  '',
  ...Array.from({ length: 60 }, (_, i) => `Paragraph ${String(i)}: the quick brown fox jumps over the lazy dog, again and again.\n`),
  '## A wide table',
  '',
  `| ${Array.from({ length: 12 }, (_, i) => `Column number ${String(i)}`).join(' | ')} |`,
  `| ${Array.from({ length: 12 }, () => '---').join(' | ')} |`,
  `| ${Array.from({ length: 12 }, (_, i) => `cell value ${String(i)}`).join(' | ')} |`,
  '',
  '## Code',
  '',
  '```ts',
  LONG_LINE,
  '```',
  '',
].join('\n');

async function exportDocument(page: Page): Promise<string> {
  await openEditorPage(page);
  const payload: DocOpenPayload = { docId: 'p1', displayName: 'print-check.md', languageId: 'markdown', newLineEol: 'lf', content: DOCUMENT, version: 1, readOnly: false };
  await page.evaluate((p) => window.__folioHost.request('doc.open', p), payload);
  const reply: HostMessage = await page.evaluate(() => window.__folioHost.request('export.html', { docId: 'p1' }));
  expect(reply.error).toBeUndefined();
  return (reply.payload as ExportHtmlResult).html;
}

test.describe('print rules of the exported document', () => {
  test('screen layout is unchanged, print layout fills the page and shows everything', async ({ page, browser }) => {
    test.setTimeout(90_000);
    const html = await exportDocument(page);
    const context = await browser.newContext();
    try {
      const view = await context.newPage();
      await view.setContent(html, { waitUntil: 'load' });

      const probe = (): Promise<Record<string, string>> =>
        view.evaluate(() => {
          const style = (selector: string, property: string): string => {
            const el = document.querySelector(selector);
            if (el === null) throw new Error(`no ${selector}`);
            return getComputedStyle(el).getPropertyValue(property);
          };
          return {
            articleMaxWidth: style('article.folio-markdown', 'max-width'),
            articlePadding: style('article.folio-markdown', 'padding-top'),
            tableDisplay: style('table', 'display'),
            preOverflow: style('pre', 'overflow-x'),
            preWhiteSpace: style('pre code', 'white-space'),
            theadDisplay: style('thead', 'display'),
            rowBreak: style('tbody tr', 'break-inside'),
            preBreak: style('pre', 'break-inside'),
            headingBreak: style('h2', 'break-after'),
            paragraphOrphans: style('p', 'orphans'),
            colorAdjust: style('body', 'print-color-adjust'),
          };
        });

      await view.emulateMedia({ media: 'screen' });
      const screen = await probe();
      expect(screen['articleMaxWidth']).toBe('980px');
      expect(screen['articlePadding']).toBe('24px');
      expect(screen['tableDisplay']).toBe('block');
      expect(screen['preOverflow']).toBe('auto');
      expect(screen['preWhiteSpace']).toBe('pre');
      expect(screen['rowBreak']).toBe('auto');
      expect(screen['headingBreak']).toBe('auto');

      await view.emulateMedia({ media: 'print' });
      const print = await probe();
      expect(print['articleMaxWidth']).toBe('none');
      expect(print['articlePadding']).toBe('0px');
      expect(print['tableDisplay']).toBe('table');
      expect(print['preOverflow']).toBe('visible');
      expect(print['preWhiteSpace']).toBe('pre-wrap');
      expect(print['theadDisplay']).toBe('table-header-group');
      expect(print['rowBreak']).toBe('avoid');
      expect(print['preBreak']).toBe('avoid');
      expect(print['headingBreak']).toBe('avoid');
      expect(print['paragraphOrphans']).toBe('3');
      expect(print['colorAdjust']).toBe('exact');

      // A dark export fills the whole sheet (margins included) with the page colour; a light one leaves the sheet white.
      const sheet = (): Promise<string> => view.evaluate(() => getComputedStyle(document.documentElement).backgroundColor);
      expect(await sheet()).toBe('rgba(0, 0, 0, 0)');
      await view.evaluate(() => { document.documentElement.setAttribute('data-folio-theme', 'dark'); });
      expect(await sheet()).toBe('rgb(30, 30, 30)');
      await view.evaluate(() => { document.documentElement.setAttribute('data-folio-theme', 'highContrast'); });
      expect(await sheet()).toBe('rgb(0, 0, 0)');
    } finally {
      await context.close();
    }
  });

  test('Edge prints the document to a multi-page PDF with the long code line wrapped inside the page', async ({ page, browser }) => {
    test.setTimeout(90_000);
    const html = await exportDocument(page);
    const context = await browser.newContext();
    try {
      const view = await context.newPage();
      await view.setContent(html, { waitUntil: 'load' });
      await view.emulateMedia({ media: 'print' });

      // The code line is far wider than a Letter page's 7.5 inch column, and the page must not scroll sideways.
      const widths = await view.evaluate(() => {
        const pre = document.querySelector('pre');
        const root = document.documentElement;
        return { preScroll: pre?.scrollWidth ?? 0, preClient: pre?.clientWidth ?? 0, rootScroll: root.scrollWidth, rootClient: root.clientWidth };
      });
      expect(widths.preScroll).toBeLessThanOrEqual(widths.preClient);
      expect(widths.rootScroll).toBeLessThanOrEqual(widths.rootClient);

      const pdf = await view.pdf({ format: 'Letter', margin: { top: '20mm', bottom: '20mm', left: '20mm', right: '20mm' }, printBackground: true });
      expect(pdf.subarray(0, 5).toString('latin1')).toBe('%PDF-');
      const pages = pdf.toString('latin1').match(/\/Type\s*\/Page(?![s\w])/g)?.length ?? 0;
      expect(pages).toBeGreaterThanOrEqual(2);
    } finally {
      await context.close();
    }
  });
});
