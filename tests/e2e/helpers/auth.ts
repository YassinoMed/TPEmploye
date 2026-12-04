import { Page, expect } from '@playwright/test';

export const ADMIN_USERNAME = process.env.E2E_ADMIN_USERNAME ?? 'admin';
export const ADMIN_PASSWORD = process.env.E2E_ADMIN_PASSWORD ?? 'Admin123!';

export const TOKEN_KEY = 'auth_token';
export const USERNAME_KEY = 'auth_username';
export const ROLE_KEY = 'auth_role';

export const apiBaseUrl = process.env.API_BASE_URL ?? 'http://localhost:5280';

/**
 * Signs the user in through the real login form and waits for the employee
 * directory to be displayed.
 *
 * Used by the authentication scenarios only: the other scenarios reuse the
 * session prepared by the global setup (see `global-setup.ts`).
 */
export async function loginAsAdmin(page: Page): Promise<void> {
  await page.goto('/login');
  await page.getByLabel(/username/i).fill(ADMIN_USERNAME);
  await page.getByLabel(/password/i).fill(ADMIN_PASSWORD);
  await page.getByRole('button', { name: /sign in/i }).click();
  await expect(page).toHaveURL(/\/EmployeeList/i);
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
}

/**
 * Authenticates through the API and injects the session into localStorage.
 * Useful for scenarios that must not depend on the shared storage state.
 */
export async function loginWithApi(page: Page): Promise<string> {
  const response = await page.request.post(`${apiBaseUrl}/api/auth/login`, {
    data: { username: ADMIN_USERNAME, password: ADMIN_PASSWORD },
  });

  expect(response.ok()).toBeTruthy();

  const payload = (await response.json()) as {
    token: string;
    username?: string;
    role?: string;
  };
  expect(payload.token).toBeTruthy();

  await page.addInitScript(
    ([key, tokenValue, username, role]) => {
      window.localStorage.setItem(key, tokenValue);
      window.localStorage.setItem('auth_username', username);
      window.localStorage.setItem('auth_role', role);
    },
    [TOKEN_KEY, payload.token, payload.username ?? ADMIN_USERNAME, payload.role ?? 'Admin'] as const,
  );

  return payload.token;
}
