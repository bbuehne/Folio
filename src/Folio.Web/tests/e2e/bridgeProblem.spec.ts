// The error view for an incompatible bridge (folio-chl): a fake host announcing another protocol major.
import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { openEditorPage } from './harness';

test('an incompatible host shows the error view instead of the editor', async ({ page }) => {
  await openEditorPage(page, {
    helloError: { code: 'version_mismatch', message: 'Host speaks protocol version 2.', details: { hostProtocolVersion: 2 } },
  });
  const view = page.locator('[role=alert][data-folio-bridge-problem="versionMismatch"]');
  await expect(view).toBeVisible();
  const heading = view.getByRole('heading', { name: 'This part of Folio is out of date', level: 1 });
  await expect(heading).toBeFocused();
  await expect(view).toContainText("Folio's bridge is version 2, but the editor page uses version 1.");
  await expect(view).toContainText('Restart Folio.');
  await expect(page.locator('#app')).toBeHidden();
  await expect(view.locator('button, a, input')).toHaveCount(0);

  const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa', 'best-practice']).analyze();
  expect(results.violations.map((v) => v.id)).toEqual([]);
});
