import { expect, test } from '@playwright/test';

test.describe('Employee directory', () => {
  test('lists seeded employees', async ({ page }) => {
    await page.goto('/EmployeeList');

    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expect(page.locator('.employee-card').first()).toBeVisible();
  });

  test('filters the directory with the search box', async ({ page }) => {
    await page.goto('/EmployeeList');

    await page.getByPlaceholder(/search/i).fill('a');

    await expect(page.locator('.employee-card')).not.toHaveCount(0);
    await expect(page.getByText(/employees?$/i).first()).toBeVisible();
  });

  test('exposes the CSV, Excel and PDF export actions', async ({ page }) => {
    await page.goto('/EmployeeList');

    await expect(page.getByRole('button', { name: /export csv/i })).toBeVisible();
    await expect(page.getByRole('button', { name: /export excel/i })).toBeVisible();
    await expect(page.getByRole('button', { name: /export pdf/i })).toBeVisible();
  });

  test('downloads an Excel export', async ({ page }) => {
    await page.goto('/EmployeeList');

    const downloadPromise = page.waitForEvent('download');
    await page.getByRole('button', { name: /export excel/i }).click();

    const download = await downloadPromise;
    expect(download.suggestedFilename()).toMatch(/\.xlsx$/i);
  });

  test('downloads a PDF export', async ({ page }) => {
    await page.goto('/EmployeeList');

    const downloadPromise = page.waitForEvent('download');
    await page.getByRole('button', { name: /export pdf/i }).click();

    const download = await downloadPromise;
    expect(download.suggestedFilename()).toMatch(/\.pdf$/i);
  });

  test('opens the employee details page from the directory', async ({ page }) => {
    await page.goto('/EmployeeList');

    await page.locator('.employee-card').first().getByRole('link', { name: /view/i }).click();

    await expect(page).toHaveURL(/\/EmployeeDetails\/\d+/i);
  });
});
