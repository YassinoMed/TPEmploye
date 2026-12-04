import { expect, test } from '@playwright/test';

test.describe('Departments', () => {
  test('lists the seeded departments', async ({ page }) => {
    await page.goto('/DepartmentList');

    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expect(page.locator('.department-card').first()).toBeVisible();
  });

  test('exposes the CSV, Excel and PDF export actions', async ({ page }) => {
    await page.goto('/DepartmentList');

    await expect(page.getByRole('button', { name: /export csv/i })).toBeVisible();
    await expect(page.getByRole('button', { name: /export excel/i })).toBeVisible();
    await expect(page.getByRole('button', { name: /export pdf/i })).toBeVisible();
  });

  test('creates a department and shows it in the list', async ({ page }) => {
    const departmentName = `E2E Department ${Date.now()}`;

    await page.goto('/DepartmentList');
    // The navigation menu also exposes an "Add Department" entry: the action
    // of the page is scoped to the main content region.
    await page.locator('#main-content').getByRole('link', { name: /add department/i }).click();

    await page.getByLabel(/department name/i).fill(departmentName);
    await page.getByRole('button', { name: /^save$/i }).click();

    await expect(page.getByText(departmentName).first()).toBeVisible();
  });

  test('rejects a duplicate department name', async ({ page }) => {
    await page.goto('/DepartmentList');
    await page.locator('#main-content').getByRole('link', { name: /add department/i }).click();

    await page.getByLabel(/department name/i).fill('IT');
    await page.getByRole('button', { name: /^save$/i }).click();

    await expect(page.getByRole('alert')).toBeVisible();
  });
});
