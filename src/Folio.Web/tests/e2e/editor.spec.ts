import { expect, test } from '@playwright/test';

test('editor.html boots, signals render-complete and makes no non-local network requests', async ({
  page,
  baseURL,
}) => {
  if (!baseURL) throw new Error('baseURL is not configured');
  const localOrigin = new URL(baseURL).origin;

  const requestedUrls: string[] = [];
  page.on('request', (request) => {
    requestedUrls.push(request.url());
  });
  const cspViolations: string[] = [];
  page.on('console', (message) => {
    if (message.type() === 'error') cspViolations.push(message.text());
  });

  await page.goto('/editor.html');

  // ARCHITECTURE 10.1: wait on the DOM marker, never on a sleep.
  const root = page.locator('html');
  await expect(root).toHaveAttribute('data-folio-render-state', 'complete');
  await expect(root).toHaveAttribute('data-folio-render-seq', '0');

  expect(requestedUrls.length).toBeGreaterThan(0);
  // Only http(s) matters here: data:/blob: URLs never leave the machine.
  const remote = requestedUrls.filter(
    (url) => /^https?:/i.test(url) && new URL(url).origin !== localOrigin,
  );
  expect(remote).toEqual([]);
  expect(cspViolations).toEqual([]);
});
