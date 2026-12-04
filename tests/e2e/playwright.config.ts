import fs from 'node:fs';
import path from 'node:path';
import { defineConfig, devices } from '@playwright/test';

const webBaseUrl = process.env.WEB_BASE_URL ?? 'http://localhost:5281';
const apiBaseUrl = process.env.API_BASE_URL ?? 'http://localhost:5280';
const projectRoot = '../..';

// The scenarios mutate the data (departments, audit trail): the API is started
// against a dedicated SQLite file so the development database stays untouched.
// The folder lives outside `test-results/` because Playwright wipes that folder
// before the web servers are started.
const e2eDataDirectory = path.join(__dirname, '.e2e-data');
fs.mkdirSync(e2eDataDirectory, { recursive: true });
const e2eDatabase = path.join(e2eDataDirectory, 'e2e.db');
const e2eOutboxDirectory = path.join(e2eDataDirectory, 'outbox');

// The database is a disposable artifact of the run, so it is recreated before
// every execution. A kept file keeps an outdated seed (the demo employees are
// only seeded on an empty database) and accumulates the departments created by
// the previous runs, which makes the assertions depend on the history of the
// machine instead of the current code.
for (const suffix of ['', '-wal', '-shm']) {
  fs.rmSync(`${e2eDatabase}${suffix}`, { force: true });
}
fs.rmSync(e2eOutboxDirectory, { recursive: true, force: true });
fs.mkdirSync(e2eOutboxDirectory, { recursive: true });

// The transactional emails are written to that outbox instead of a real relay:
// the scenarios read the verification link from it and complete the activation.
process.env.E2E_OUTBOX_DIRECTORY = e2eOutboxDirectory;

const apiCommand = [
  `ASPNETCORE_ENVIRONMENT=Testing ConnectionStrings__DefaultConnection="Data Source=${e2eDatabase}" Email__OutboxDirectory=${e2eOutboxDirectory}`,
  'dotnet run --project EmployeeManagement.Api/EmployeeManagement.Api.csproj',
  // launchSettings.json force Development et recharge .env : sans ce drapeau,
  // l'environnement Testing du préfixe ci-dessus est écrasé.
  '--no-launch-profile',
  `--urls ${apiBaseUrl}`,
].join(' ');

// Session prepared once by the global setup (see `global-setup.ts`).
const authState = path.join(__dirname, '.auth', 'admin-state.json');

export default defineConfig({
  testDir: './specs',
  // The recorded QA journey is a standalone suite: it needs its own video
  // artifacts and is run with `npx playwright test -c playwright.qa.config.ts`.
  // Keeping it out of the default suite also keeps the E2E count at 31 and
  // avoids recording a long video on every CI run.
  testIgnore: /qa-browser-journey\.spec\.ts/,
  outputDir: './test-results',
  globalSetup: './global-setup.ts',
  timeout: 60_000,
  expect: {
    timeout: 15_000,
  },
  // The suite mutates shared data (employees, departments, audit trail), so the
  // scenarios run sequentially to stay deterministic.
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI
    ? [['github'], ['html', { open: 'never' }], ['list']]
    : [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: webBaseUrl,
    storageState: authState,
    trace: 'on-first-retry',
    screenshot: 'only-on-failure',
    video: 'retain-on-failure',
    actionTimeout: 15_000,
    navigationTimeout: 30_000,
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'] },
    },
  ],
  webServer: [
    {
      command: apiCommand,
      cwd: projectRoot,
      url: `${apiBaseUrl}/health/live`,
      // The API is always restarted by the suite: it needs its own isolated
      // database, and the "Testing" environment disables the authentication
      // rate limiter (10 requests/minute) that the whole suite would exhaust.
      // The environment also keeps the `.env` file out of the run, so no real
      // SMTP relay is contacted and the emails land in the local outbox.
      reuseExistingServer: false,
      // Le taux de requêtes auth est désactivé (environnement Testing), l'outbox
      // fichier reçoit les e-mails (pas de relais SMTP) et la base dédiée est
      // fournie via la connexion inline ci-dessus.
      env: {},
      timeout: 240_000,
      stdout: 'pipe',
      stderr: 'pipe',
    },
    {
      command: `dotnet run --project EmployeeManagement.Web/EmployeeManagement.Web.csproj --urls ${webBaseUrl}`,
      cwd: projectRoot,
      url: webBaseUrl,
      // The client is stateless, but a reused dev server would serve the assets
      // of a previous build: the suite always starts the current one.
      reuseExistingServer: false,
      timeout: 240_000,
      stdout: 'pipe',
      stderr: 'pipe',
    },
  ],
});
