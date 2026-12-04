import { expect, test } from '@playwright/test';

test.describe('Audit trail', () => {
  test('is reachable from the navigation menu for administrators', async ({ page }) => {
    await page.goto('/');

    await page
      .getByRole('navigation', { name: /main navigation/i })
      .getByRole('link', { name: /audit trail/i })
      .click();

    await expect(page).toHaveURL(/\/audit/i);
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  });

  test('renders the audit filters and the export action', async ({ page }) => {
    await page.goto('/audit');

    await expect(page.getByLabel(/entity type/i)).toBeVisible();
    await expect(page.getByLabel(/^action$/i)).toBeVisible();
    await expect(page.getByLabel(/from date/i)).toBeVisible();
    await expect(page.getByLabel(/to date/i)).toBeVisible();
    await expect(page.getByRole('button', { name: /export audit log/i })).toBeVisible();
  });

  test('records a change and shows it in the trail', async ({ page }) => {
    const departmentName = `Audit E2E ${Date.now()}`;

    await page.goto('/DepartmentList');
    await page.locator('#main-content').getByRole('link', { name: /add department/i }).click();
    await page.getByLabel(/department name/i).fill(departmentName);
    await page.getByRole('button', { name: /^save$/i }).click();
    await expect(page.getByText(departmentName).first()).toBeVisible();

    await page.goto('/audit');
    await expect(page.getByRole('table')).toBeVisible();
    await expect(page.getByRole('table').getByText(/created/i).first()).toBeVisible();
  });

  test('downloads the audit log as CSV', async ({ page }) => {
    await page.goto('/audit');

    const downloadPromise = page.waitForEvent('download');
    await page.getByRole('button', { name: /export audit log/i }).click();

    const download = await downloadPromise;
    expect(download.suggestedFilename()).toMatch(/\.csv$/i);
  });
});
