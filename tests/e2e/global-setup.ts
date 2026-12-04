import fs from 'node:fs';
import path from 'node:path';
import { request } from '@playwright/test';

const ADMIN_USERNAME = process.env.E2E_ADMIN_USERNAME ?? 'admin';
const ADMIN_PASSWORD = process.env.E2E_ADMIN_PASSWORD ?? 'Admin123!';

const apiBaseUrl = process.env.API_BASE_URL ?? 'http://localhost:5280';
const webBaseUrl = process.env.WEB_BASE_URL ?? 'http://localhost:5281';

export const authStatePath = path.join(__dirname, '.auth', 'admin-state.json');

/**
 * Authenticates once against the API and stores the resulting session in a
 * Playwright storage state.
 *
 * The suite reuses that state for every scenario, which keeps the login
 * endpoint (rate limited to 10 requests/minute) out of the hot path. The
 * authentication scenarios use their own empty state to exercise the form.
 */
export default async function globalSetup(): Promise<void> {
  const context = await request.newContext({ baseURL: apiBaseUrl });

  try {
    const response = await context.post('/api/auth/login', {
      data: { username: ADMIN_USERNAME, password: ADMIN_PASSWORD },
    });

    if (!response.ok()) {
      throw new Error(
        `Unable to authenticate "${ADMIN_USERNAME}" (HTTP ${response.status()}): ${await response.text()}`,
      );
    }

    const payload = (await response.json()) as {
      token?: string;
      refreshToken?: string;
      accessTokenExpiresAt?: string;
      refreshTokenExpiresAt?: string;
      username?: string;
      role?: string;
    };

    if (!payload.token) {
      throw new Error('The login response did not contain a token.');
    }

    const localStorageEntries = [
      { name: 'auth_token', value: payload.token },
      { name: 'auth_username', value: payload.username ?? ADMIN_USERNAME },
      { name: 'auth_role', value: payload.role ?? 'Admin' },
    ];

    // The client stores the rotating refresh token and both expirations; without
    // them it considers the session incomplete and redirects to /login.
    if (payload.refreshToken) {
      localStorageEntries.push(
        { name: 'auth_refresh_token', value: payload.refreshToken },
      );
    }

    if (payload.accessTokenExpiresAt) {
      localStorageEntries.push({
        name: 'auth_token_expires_at',
        value: new Date(payload.accessTokenExpiresAt).toISOString(),
      });
    }

    if (payload.refreshTokenExpiresAt) {
      localStorageEntries.push({
        name: 'auth_refresh_token_expires_at',
        value: new Date(payload.refreshTokenExpiresAt).toISOString(),
      });
    }

    const state = {
      cookies: [],
      origins: [
        {
          origin: new URL(webBaseUrl).origin,
          localStorage: localStorageEntries,
        },
      ],
    };

    fs.mkdirSync(path.dirname(authStatePath), { recursive: true });
    fs.writeFileSync(authStatePath, JSON.stringify(state, null, 2));
  } finally {
    await context.dispose();
  }
}
