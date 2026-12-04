import fs from 'node:fs';
import path from 'node:path';
import { defineConfig, devices } from '@playwright/test';

const webBaseUrl = process.env.WEB_BASE_URL ?? 'http://localhost:5281';
const apiBaseUrl = process.env.API_BASE_URL ?? 'http://localhost:5280';
const projectRoot = '../..';

// Base de données dédiée et jetable pour le spec QA (isolée de la base de dev).
const qaDatabase = '/tmp/qa-e2e.db';
const qaOutboxDirectory = '/tmp/qa-e2e-outbox';

for (const suffix of ['', '-wal', '-shm']) {
  fs.rmSync(`${qaDatabase}${suffix}`, { force: true });
}
fs.rmSync(qaOutboxDirectory, { recursive: true, force: true });
fs.mkdirSync(qaOutboxDirectory, { recursive: true });

// Les e-mails transactionnels atterrissent dans cet outbox (pas de relais SMTP
// en environnement Testing) ; le spec QA y lit le lien de vérification du compte.
process.env.E2E_OUTBOX_DIRECTORY = qaOutboxDirectory;

const apiCommand = [
  `ASPNETCORE_ENVIRONMENT=Testing ConnectionStrings__DefaultConnection="Data Source=${qaDatabase}" Email__OutboxDirectory=${qaOutboxDirectory}`,
  'dotnet run --project EmployeeManagement.Api/EmployeeManagement.Api.csproj',
  // launchSettings.json force Development et recharge .env : sans ce drapeau,
  // l'environnement Testing du préfixe ci-dessus est écrasé.
  '--no-launch-profile',
  `--urls ${apiBaseUrl}`,
].join(' ');

export default defineConfig({
  testDir: './specs',
  testMatch: /qa-browser-journey\.spec\.ts/,
  outputDir: './test-artifacts',
  globalSetup: undefined,
  timeout: 60_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: webBaseUrl,
    // Contexte frais (pas de session partagée) : le spec QA se connecte lui-même.
    storageState: { cookies: [], origins: [] },
    video: { mode: 'on', size: { width: 1280, height: 720 } },
    screenshot: 'only-on-failure',
    actionTimeout: 15_000,
    navigationTimeout: 30_000,
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
  ],
  webServer: [
    {
      command: apiCommand,
      cwd: projectRoot,
      url: `${apiBaseUrl}/health/live`,
      // Toujours redémarré : base dédiée + environnement Testing (rate limiter
      // auth désactivé, pas de relais SMTP, outbox fichier).
      reuseExistingServer: false,
      // Le taux de requêtes auth est désactivé (environnement Testing), l'outbox
      // fichier reçoit les e-mails (pas de relais SMTP) et la base dédiée est
      // fournie via la connexion inline ci-dessus (toute la configuration passe
      // par la commande, Playwright ne propageant pas toujours `env` de façon
      // fiable).
      env: {},
      timeout: 240_000,
      stdout: 'pipe',
      stderr: 'pipe',
    },
    {
      command: `dotnet run --project EmployeeManagement.Web/EmployeeManagement.Web.csproj --urls ${webBaseUrl}`,
      cwd: projectRoot,
      url: webBaseUrl,
      reuseExistingServer: false,
      timeout: 240_000,
      stdout: 'pipe',
      stderr: 'pipe',
    },
  ],
});
