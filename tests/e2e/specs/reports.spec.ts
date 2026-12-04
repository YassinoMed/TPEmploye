import { expect, test } from '@playwright/test';

test.describe('Reports and dashboard', () => {
  test('renders the workforce statistics', async ({ page }) => {
    await page.goto('/reports');

    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expect(page.getByText(/total employees/i).first()).toBeVisible();
    await expect(page.getByText(/employees by department/i).first()).toBeVisible();
    await expect(page.getByText(/employees by gender/i).first()).toBeVisible();
  });

  test('exposes the CSV, Excel and PDF export actions', async ({ page }) => {
    await page.goto('/reports');

    await expect(page.getByRole('button', { name: /export csv/i })).toBeVisible();
    await expect(page.getByRole('button', { name: /export excel/i })).toBeVisible();
    await expect(page.getByRole('button', { name: /export pdf/i })).toBeVisible();
  });

  test('downloads a PDF report', async ({ page }) => {
    await page.goto('/reports');

    const downloadPromise = page.waitForEvent('download');
    await page.getByRole('button', { name: /export pdf/i }).click();

    const download = await downloadPromise;
    expect(download.suggestedFilename()).toMatch(/\.pdf$/i);
  });
});
