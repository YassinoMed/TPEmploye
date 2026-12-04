import { expect, test } from '@playwright/test';
import { ADMIN_PASSWORD, ADMIN_USERNAME } from '../helpers/auth';

// The authentication scenarios start from a clean browser context.
test.use({ storageState: { cookies: [], origins: [] } });

test.describe('Authentication', () => {
  test('unauthenticated visitors are redirected away from protected pages', async ({ page }) => {
    await page.goto('/EmployeeList');

    await expect(page).toHaveURL(/\/login/i);
    await expect(page.getByRole('heading', { name: /login/i })).toBeVisible();
  });

  test('invalid credentials show an error and keep the user signed out', async ({ page }) => {
    await page.goto('/login');
    await page.getByLabel(/username/i).fill(ADMIN_USERNAME);
    await page.getByLabel(/password/i).fill('definitely-wrong-password');
    await page.getByRole('button', { name: /sign in/i }).click();

    await expect(page.getByRole('alert')).toContainText(/invalid username or password/i);
    await expect(page).toHaveURL(/\/login/i);
  });

  test('a valid administrator can sign in and reach the employee directory', async ({ page }) => {
    await page.goto('/login');
    await page.getByLabel(/username/i).fill(ADMIN_USERNAME);
    await page.getByLabel(/password/i).fill(ADMIN_PASSWORD);
    await page.getByRole('button', { name: /sign in/i }).click();

    await expect(page).toHaveURL(/\/EmployeeList/i);
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expect(page.getByRole('button', { name: /export excel/i })).toBeVisible();
  });

  test('signing out clears the session and blocks protected pages again', async ({ page }) => {
    await page.goto('/login');
    await page.getByLabel(/username/i).fill(ADMIN_USERNAME);
    await page.getByLabel(/password/i).fill(ADMIN_PASSWORD);
    await page.getByRole('button', { name: /sign in/i }).click();
    await expect(page).toHaveURL(/\/EmployeeList/i);

    await page.getByRole('button', { name: /logout/i }).click();
    await expect(page).toHaveURL(/\/login/i);

    await page.goto('/reports');
    await expect(page).toHaveURL(/\/login/i);
  });
});
