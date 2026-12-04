/**
 * Real-browser verification harness (backlog item #30).
 *
 * The Playwright suite drives the Chromium build bundled with Playwright. This
 * harness closes the remaining gap: it drives the **real Google Chrome** that
 * is installed on the machine, through the **Chrome DevTools Protocol** (the
 * exact transport the Chrome DevTools MCP uses). Playwright is only used as a
 * CDP client (`chromium.connectOverCDP`), so the browser engine, the
 * rendering pipeline and the DevTools instrumentation are the genuine ones.
 *
 * Phases (see the browser-qa skill):
 *   1. Smoke     : console errors, network failures, Core Web Vitals, screenshots
 *   2. Interaction: navigation crawl, login/error/logout flow, form states
 *   3. Visual    : 3 breakpoints (375 / 768 / 1440), horizontal overflow, CLS
 *   4. A11y      : axe-core (WCAG 2.2 AA), keyboard navigation, landmarks
 *
 * Deliverables (in `./test-artifacts/`):
 *   - `video/qa-session.webm` + `qa-session.mp4` : the recorded session,
 *   - `screenshots/*.png`                       : the key visual proofs,
 *   - `qa-report.json`                          : the machine-readable results,
 *   - `QA_REPORT.md`                            : the human-readable report.
 *
 * Safety: the API runs against a **dedicated temporary SQLite file**, so the
 * development database is never touched. Only the seeded administrator account
 * is used (a test credential) and no destructive journey is exercised.
 *
 * Usage:
 *   node tests/e2e/browser-qa/run-browser-qa.mjs
 */

import { chromium } from 'playwright';
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const E2E_DIR = path.resolve(HERE, '..');
const PROJECT_ROOT = path.resolve(E2E_DIR, '../..');

const CHROME_PATH = '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const CDP_PORT = Number(process.env.QA_CDP_PORT ?? 9333);
const API_URL = process.env.QA_API_URL ?? 'http://localhost:5380';
const WEB_URL = process.env.QA_WEB_URL ?? 'http://localhost:5381';
const ADMIN_USERNAME = process.env.QA_ADMIN_USERNAME ?? 'admin';
const ADMIN_PASSWORD = process.env.QA_ADMIN_PASSWORD ?? 'Admin123!';

const ARTIFACTS_DIR = path.join(PROJECT_ROOT, 'test-artifacts');
const SCREENSHOT_DIR = path.join(ARTIFACTS_DIR, 'screenshots');
const VIDEO_DIR = path.join(ARTIFACTS_DIR, 'video');
const REPORT_JSON = path.join(ARTIFACTS_DIR, 'qa-report.json');
const REPORT_MD = path.join(ARTIFACTS_DIR, 'QA_REPORT.md');
const VIDEO_WEBM = path.join(VIDEO_DIR, 'qa-session.webm');
const VIDEO_MP4 = path.join(VIDEO_DIR, 'qa-session.mp4');

// The pages under verification. The public ones come first (no session yet).
const PUBLIC_PAGES = [
  { route: '/login', name: 'login' },
  { route: '/register', name: 'register' },
  { route: '/forgot-password', name: 'forgot-password' },
  { route: '/', name: 'home' },
];

const AUTHENTICATED_PAGES = [
  { route: '/EmployeeList', name: 'employee-list' },
  { route: '/DepartmentList', name: 'department-list' },
  { route: '/reports', name: 'reports' },
  { route: '/UserList', name: 'user-list' },
  { route: '/audit', name: 'audit' },
  { route: '/EmployeeTrash', name: 'employee-trash' },
  { route: '/ChangePassword', name: 'change-password' },
  { route: '/editemployee', name: 'edit-employee' },
  { route: '/editdepartment', name: 'edit-department' },
];

const BREAKPOINTS = [
  { name: 'mobile-375', width: 375, height: 812 },
  { name: 'tablet-768', width: 768, height: 1024 },
  { name: 'desktop-1440', width: 1440, height: 900 },
];

const AXE_TAGS = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

/** Thresholds from web.dev (Core Web Vitals). */
const VITAL_THRESHOLDS = { lcp: 2500, cls: 100, inp: 200 };

const results = {
  startedAt: new Date().toISOString(),
  browser: {},
  smoke: [],
  interactions: [],
  visual: [],
  accessibility: [],
  consoleErrors: [],
  networkFailures: [],
  expectedOutcomes: [],
  navigationAborts: [],
  notes: [],
  verdict: null,
};

// --------------------------------------------------------------- utilities

function log(message) {
  console.log(`[browser-qa] ${message}`);
}

async function waitForHttp(url, timeoutMs = 240_000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    try {
      const response = await fetch(url);
      if (response.ok || response.status < 500) {
        return true;
      }
    } catch {
      // The server is not listening yet.
    }
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  throw new Error(`The endpoint ${url} did not answer within ${timeoutMs} ms.`);
}

/** Waits for the Blazor runtime to have rendered the page. */
async function waitForBlazor(page) {
  await page.waitForFunction(
    () => {
      const app = document.querySelector('#app');
      return app && app.children.length > 0;
    },
    undefined,
    { timeout: 60_000 },
  );
}

// ------------------------------------------------------- server lifecycle

const children = [];

function spawnProcess(command, args, options = {}) {
  const child = spawn(command, args, {
    stdio: ['ignore', 'pipe', 'pipe'],
    ...options,
  });
  children.push(child);
  return child;
}

async function startServers() {
  const dataDirectory = path.join(os.tmpdir(), `employee-management-browser-qa-${Date.now()}`);
  fs.mkdirSync(dataDirectory, { recursive: true });
  const databasePath = path.join(dataDirectory, 'browser-qa.db');

  log(`Starting the API on ${API_URL} (dedicated database: ${databasePath})`);
  spawnProcess(
    'dotnet',
    [
      'run',
      '--project',
      'EmployeeManagement.Api/EmployeeManagement.Api.csproj',
      '--urls',
      API_URL,
    ],
    {
      cwd: PROJECT_ROOT,
      env: {
        ...process.env,
        ConnectionStrings__DefaultConnection: `Data Source=${databasePath}`,
        // The CORS policy is a strict allow-list (backlog item #6): the origin
        // of the QA client has to be declared explicitly, exactly as an
        // operator would do for a real deployment.
        Cors__AllowedOrigins: WEB_URL,
        // No SMTP relay in this harness: transactional e-mails are written to
        // the local outbox (no real credentials are manipulated).
        ASPNETCORE_ENVIRONMENT: 'Testing',
      },
    },
  );

  log(`Starting the Blazor client on ${WEB_URL}`);
  spawnProcess(
    'dotnet',
    [
      'run',
      '--project',
      'EmployeeManagement.Web/EmployeeManagement.Web.csproj',
      '--urls',
      WEB_URL,
    ],
    { cwd: PROJECT_ROOT },
  );

  await waitForHttp(`${API_URL}/health/live`);
  await waitForHttp(WEB_URL);
  log('Both servers are up.');
  return dataDirectory;
}

// --------------------------------------------------------- chrome / CDP

async function launchChrome() {
  if (!fs.existsSync(CHROME_PATH)) {
    throw new Error(`Google Chrome was not found at ${CHROME_PATH}.`);
  }

  const profileDirectory = path.join(
    os.tmpdir(),
    `employee-management-chrome-profile-${Date.now()}`,
  );
  fs.mkdirSync(profileDirectory, { recursive: true });

  log(`Launching the real Google Chrome with the DevTools protocol on port ${CDP_PORT}`);
  const child = spawnProcess(
    CHROME_PATH,
    [
      `--remote-debugging-port=${CDP_PORT}`,
      '--remote-allow-origins=*',
      `--user-data-dir=${profileDirectory}`,
      '--headless=new',
      '--no-first-run',
      '--no-default-browser-check',
      '--disable-background-networking',
      '--disable-sync',
      '--window-size=1440,900',
      'about:blank',
    ],
    { stdio: ['ignore', 'pipe', 'pipe'] },
  );

  child.stderr.on('data', () => {
    // Chrome is verbose on stderr; the noise is not interesting.
  });

  await waitForHttp(`http://127.0.0.1:${CDP_PORT}/json/version`);
  const version = await (await fetch(`http://127.0.0.1:${CDP_PORT}/json/version`)).json();

  results.browser = {
    product: version['Browser'],
    userAgent: version['User-Agent'],
    protocol: version['Protocol-Version'],
    executable: CHROME_PATH,
    mode: 'headless=new (moteur Chrome réel)',
    cdpPort: CDP_PORT,
  };
  log(`Connected to ${version['Browser']}`);

  return { profileDirectory, child };
}

// -------------------------------------------------------- page measurement

/**
 * Collects the console errors and the failed requests of a page.
 *
 * Three buckets are kept apart so the verdict never mixes an application
 * defect with an expected outcome of the test itself:
 *
 *  - `consoleErrors` / `networkFailures`: real defects (the verdict is built
 *    on them),
 *  - `expectedOutcomes`: responses the scenario asks for on purpose (the 401
 *    of the invalid-credentials test),
 *  - `navigationAborts`: requests cancelled by the browser because a
 *    navigation started while they were in flight (the logout, the crawl).
 *
 * The distinction relies on the Chrome DevTools Protocol: `Network.loadingFailed`
 * carries a `canceled` flag which is `true` only when the browser itself
 * cancelled the request (page unload, navigation, tab close) and `false` for a
 * genuine network failure (DNS, connection refused, timeout).
 */
async function attachCollectors(page, options = {}) {
  const isExpected = options.expected ?? (() => false);
  const consoleErrors = [];
  const networkFailures = [];
  const expectedOutcomes = [];
  const navigationAborts = [];

  page.on('console', (message) => {
    if (message.type() !== 'error') {
      return;
    }
    const location = message.location();
    const entry = { text: redact(message.text()), location };
    const url = location?.url ?? '';

    if (isExpected({ url, reason: entry.text, kind: 'console' })) {
      expectedOutcomes.push({ ...entry, kind: 'console', url });
      return;
    }

    consoleErrors.push(entry);
  });

  page.on('pageerror', (error) => {
    const entry = { text: redact(error.message), location: null };
    if (isExpected({ url: '', reason: entry.text, kind: 'pageerror' })) {
      expectedOutcomes.push({ ...entry, kind: 'pageerror' });
      return;
    }
    consoleErrors.push(entry);
  });

  // --- network failures, discriminated with the CDP `canceled` flag
  let cdp = null;
  const requestUrls = new Map();

  try {
    cdp = await page.context().newCDPSession(page);
    await cdp.send('Network.enable');

    cdp.on('Network.requestWillBeSent', (event) => {
      requestUrls.set(event.requestId, event.request.url);
    });

    cdp.on('Network.loadingFailed', (event) => {
      const url = requestUrls.get(event.requestId) ?? '(url inconnue)';
      const entry = {
        url,
        reason: event.errorText,
        canceled: Boolean(event.canceled),
      };

      if (isExpected(entry)) {
        expectedOutcomes.push(entry);
        return;
      }

      if (entry.canceled) {
        navigationAborts.push(entry);
        return;
      }

      networkFailures.push(entry);
    });
  } catch (error) {
    // Without the DevTools protocol the cancellations cannot be told apart
    // from the real failures: the check then reports everything.
    results.notes.push(
      `CDP indisponible pour cette page (${error.message}) : les annulations de navigation ne sont pas distinguées.`,
    );
  }

  page.on('response', (response) => {
    const status = response.status();
    if (status < 400) {
      return;
    }
    // The favicon is not served by the Blazor host: this noise is not a defect.
    if (response.url().endsWith('/favicon.ico')) {
      return;
    }
    const entry = { url: response.url(), reason: `HTTP ${status}` };
    if (isExpected(entry)) {
      expectedOutcomes.push(entry);
      return;
    }
    networkFailures.push(entry);
  });

  return {
    consoleErrors,
    networkFailures,
    expectedOutcomes,
    navigationAborts,
    async dispose() {
      if (cdp) {
        try {
          await cdp.detach();
        } catch {
          // The session is already closed with the page.
        }
      }
    },
  };
}

/** Removes the tokens and the credentials from the captured texts. */
function redact(text) {
  return String(text)
    .replace(/eyJ[A-Za-z0-9._-]{20,}/g, '[JWT masqué]')
    .replace(/(Bearer\s+)[A-Za-z0-9._-]+/gi, '$1[JWT masqué]')
    .replace(/Admin123!/g, '[mot de passe masqué]');
}

async function measureVitals(page) {
  return page.evaluate(() => {
    const vitals = window.__qaVitals ?? { lcp: 0, cls: 0, inp: 0, shifts: [] };
    return {
      lcp: Math.round(vitals.lcp),
      cls: Number(vitals.cls.toFixed(4)),
      inp: Math.round(vitals.inp),
      shifts: vitals.shifts,
    };
  });
}

async function measureOverflow(page) {
  return page.evaluate(() => {
    const documentWidth = document.documentElement.scrollWidth;
    const viewportWidth = window.innerWidth;
    const overflowing = [];

    for (const element of document.querySelectorAll('body *')) {
      const rect = element.getBoundingClientRect();
      if (rect.width === 0 || rect.height === 0) {
        continue;
      }
      if (rect.right > viewportWidth + 1 || rect.left < -1) {
        overflowing.push({
          tag: element.tagName.toLowerCase(),
          id: element.id || null,
          className:
            typeof element.className === 'string' ? element.className.slice(0, 80) : null,
          left: Math.round(rect.left),
          right: Math.round(rect.right),
        });
      }
    }

    return {
      viewportWidth,
      documentWidth,
      horizontalOverflow: documentWidth > viewportWidth + 1,
      overflowingElements: overflowing.slice(0, 10),
    };
  });
}

async function collectLandmarks(page) {
  return page.evaluate(() => ({
    main: document.querySelectorAll('main').length,
    nav: document.querySelectorAll('nav').length,
    header: document.querySelectorAll('header').length,
    footer: document.querySelectorAll('footer').length,
    skipLink: document.querySelector('a[href^="#"]')?.textContent?.trim() ?? null,
    htmlLang: document.documentElement.lang,
    h1: Array.from(document.querySelectorAll('h1')).map((h) => h.textContent.trim()),
  }));
}

// ------------------------------------------------------------- axe-core

async function runAxe(page) {
  const axeSource = fs.readFileSync(
    path.join(E2E_DIR, 'node_modules', 'axe-core', 'axe.min.js'),
    'utf8',
  );
  await page.addScriptTag({ content: axeSource });

  return page.evaluate(async (tags) => {
    const results = await window.axe.run(document, {
      runOnly: { type: 'tag', values: tags },
      resultTypes: ['violations'],
    });

    return results.violations.map((violation) => ({
      id: violation.id,
      impact: violation.impact,
      help: violation.help,
      nodes: violation.nodes.length,
      targets: violation.nodes.slice(0, 3).map((node) => node.target.join(' ')),
    }));
  }, AXE_TAGS);
}

// ------------------------------------------------------------- phase 1/3

async function inspectPage(context, target, { withScreenshot = true, breakpoints = null } = {}) {
  const page = await context.newPage();
  const collectors = await attachCollectors(page);

  const viewports = breakpoints ?? [{ name: 'desktop-1440', width: 1440, height: 900 }];
  const perViewport = [];
  let videoPath = null;

  for (const viewport of viewports) {
    await page.setViewportSize({ width: viewport.width, height: viewport.height });

    const started = Date.now();
    const response = await page.goto(`${WEB_URL}${target.route}`, {
      waitUntil: 'domcontentloaded',
      timeout: 60_000,
    });
    await waitForBlazor(page);
    // The Blazor runtime downloads the WASM payload: give the page time to
    // settle so LCP and CLS are measured on a stable frame.
    await page.waitForTimeout(2500);

    const loadMs = Date.now() - started;
    const vitals = await measureVitals(page);
    const overflow = await measureOverflow(page);
    const landmarks = await collectLandmarks(page);

    if (withScreenshot) {
      const screenshotName = `${target.name}-${viewport.name}.png`;
      await page.screenshot({
        path: path.join(SCREENSHOT_DIR, screenshotName),
        fullPage: false,
      });
    }

    perViewport.push({
      viewport: viewport.name,
      width: viewport.width,
      status: response?.status() ?? 0,
      loadMs,
      vitals,
      overflow,
      landmarks,
    });
  }

  // The video of this page is finalised when the page closes: capture its path
  // before disposing the collectors, then close the page.
  try {
    const video = page.video();
    if (video) {
      videoPath = video.path();
    }
  } catch {
    // Video not available for this page.
  }

  results.consoleErrors.push(
    ...collectors.consoleErrors.map((entry) => ({ page: target.name, ...entry })),
  );
  results.networkFailures.push(
    ...collectors.networkFailures.map((entry) => ({ page: target.name, ...entry })),
  );
  results.expectedOutcomes.push(
    ...collectors.expectedOutcomes.map((entry) => ({ page: target.name, ...entry })),
  );
  results.navigationAborts.push(
    ...collectors.navigationAborts.map((entry) => ({ page: target.name, ...entry })),
  );

  await collectors.dispose();
  await page.close();

  return { perViewport, videoPath };
}

/** Signs the administrator in through the real login form. */
async function performLogin(page) {
  await page.goto(`${WEB_URL}/login`, { waitUntil: 'domcontentloaded' });
  await waitForBlazor(page);
  await page.fill('#username', ADMIN_USERNAME);
  await page.fill('#password', ADMIN_PASSWORD);
  await page.click('button[type="submit"]');
  await page.waitForURL(/\/EmployeeList/i, { timeout: 30_000 });
  await waitForBlazor(page);
  await page.waitForSelector('#nav-menu a.nav-link', { timeout: 30_000 });
}

// ----------------------------------------------------------- phase 2

async function testInteractions(context) {
  const page = await context.newPage();
  // The first scenario deliberately submits invalid credentials: the 401 of
  // the login endpoint is the expected outcome of that test, not a defect.
  const collectors = await attachCollectors(page, {
    expected: (entry) =>
      (entry.url ?? '').endsWith('/api/auth/login') &&
      /401/.test(`${entry.reason ?? ''} ${entry.text ?? ''}`),
  });
  const checks = [];

  const record = (name, passed, detail) => {
    checks.push({ name, passed, detail });
    log(`${passed ? '✓' : '✗'} ${name} — ${detail}`);
  };

  let videoPath = null;

  // --- invalid credentials -> error state
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(`${WEB_URL}/login`, { waitUntil: 'domcontentloaded' });
  await waitForBlazor(page);
  await page.fill('#username', 'admin');
  await page.fill('#password', 'wrong-password');
  await page.click('button[type="submit"]');
  await page.waitForSelector('.alert-danger', { timeout: 20_000 });
  const errorText = (await page.textContent('.alert-danger'))?.trim() ?? '';
  record(
    'Login with invalid credentials shows an error',
    errorText.length > 0,
    `Message displayed: "${errorText}"`,
  );

  // --- demonstration credentials are hidden by default (#9)
  const demoVisible = await page.evaluate(() =>
    Array.from(document.querySelectorAll('p')).some((p) =>
      /demo account/i.test(p.textContent ?? ''),
    ),
  );
  record(
    'The demonstration credentials are not displayed by default',
    demoVisible === false,
    demoVisible
      ? 'A "Demo account" block was found on the login page.'
      : 'No "Demo account" block on the login page.',
  );

  // --- valid credentials -> protected page
  await page.fill('#username', ADMIN_USERNAME);
  await page.fill('#password', ADMIN_PASSWORD);
  await page.click('button[type="submit"]');
  await page.waitForURL(/\/EmployeeList/i, { timeout: 30_000 });
  await waitForBlazor(page);
  await page.waitForSelector('#nav-menu a.nav-link', { timeout: 30_000 });
  record('Login with valid credentials opens the employee directory', true, 'Redirected to /EmployeeList.');

  const tokenStored = await page.evaluate(() => ({
    token: Boolean(localStorage.getItem('auth_token')),
    refresh: Boolean(localStorage.getItem('auth_refresh_token')),
    role: localStorage.getItem('auth_role'),
  }));
  record(
    'The session is persisted in localStorage',
    tokenStored.token && tokenStored.refresh,
    `auth_token=${tokenStored.token}, auth_refresh_token=${tokenStored.refresh}, role=${tokenStored.role}`,
  );

  // --- navigation crawl: every link of the sidebar must open a page
  // The menu renders its links asynchronously (localization + auth state).
  await page.waitForSelector('#nav-menu a.nav-link', { timeout: 30_000 });
  const links = await page.evaluate(() =>
    Array.from(document.querySelectorAll('#nav-menu a.nav-link')).map((a) => ({
      href: a.getAttribute('href'),
      label: a.textContent.trim(),
    })),
  );

  const deadLinks = [];
  for (const link of links) {
    if (!link.href || link.href === '') {
      continue;
    }
    const target = `${WEB_URL}/${link.href.replace(/^\//, '')}`;
    const response = await page.goto(target, { waitUntil: 'domcontentloaded' });
    await waitForBlazor(page);
    const status = response?.status() ?? 0;
    if (status >= 400) {
      deadLinks.push({ ...link, status });
    }
  }
  record(
    'Every navigation link opens a page',
    deadLinks.length === 0,
    deadLinks.length === 0
      ? `${links.length} links tested, none returned an error.`
      : `${deadLinks.length} broken link(s): ${deadLinks.map((l) => `${l.href} (${l.status})`).join(', ')}`,
  );

  // --- a form with invalid data shows its error state
  await page.goto(`${WEB_URL}/editemployee`, { waitUntil: 'domcontentloaded' });
  await waitForBlazor(page);
  await page.waitForTimeout(1200);
  const submit = page.locator('button[type="submit"]').first();
  if ((await submit.count()) > 0) {
    await submit.click();
    await page.waitForTimeout(1200);
    const validationMessages = await page.evaluate(
      () => document.querySelectorAll('.validation-message, .text-danger').length,
    );
    record(
      'The employee form reports its validation errors',
      validationMessages > 0,
      `${validationMessages} validation message(s) displayed after an empty submission.`,
    );
  } else {
    record('The employee form reports its validation errors', false, 'No submit button found.');
  }

  // --- logout
  await page.goto(`${WEB_URL}/EmployeeList`, { waitUntil: 'domcontentloaded' });
  await waitForBlazor(page);
  await page.waitForTimeout(800);
  const logoutButton = page.locator('#nav-menu button', { hasText: /log ?out|sign out|déconnexion/i });
  if ((await logoutButton.count()) > 0) {
    await logoutButton.first().click();
    await page.waitForURL(/\/login/i, { timeout: 20_000 });
    const cleared = await page.evaluate(() => !localStorage.getItem('auth_token'));
    record(
      'The logout clears the session and returns to the login page',
      cleared,
      cleared ? 'localStorage cleared, redirected to /login.' : 'The token is still in localStorage.',
    );
  } else {
    record('The logout clears the session and returns to the login page', false, 'No logout button found.');
  }

  try {
    const video = page.video();
    if (video) {
      videoPath = video.path();
    }
  } catch {
    // Video not available for this page.
  }

  results.consoleErrors.push(
    ...collectors.consoleErrors.map((entry) => ({ page: 'interactions', ...entry })),
  );
  results.networkFailures.push(
    ...collectors.networkFailures.map((entry) => ({ page: 'interactions', ...entry })),
  );
  results.expectedOutcomes.push(
    ...collectors.expectedOutcomes.map((entry) => ({ page: 'interactions', ...entry })),
  );
  results.navigationAborts.push(
    ...collectors.navigationAborts.map((entry) => ({ page: 'interactions', ...entry })),
  );

  await collectors.dispose();
  await page.close();

  return { checks, videoPath };
}

// ----------------------------------------------------------- phase 4

async function testKeyboardNavigation(page) {
  const sequence = [];
  await page.keyboard.press('Tab');
  for (let index = 0; index < 12; index += 1) {
    const focused = await page.evaluate(() => {
      const element = document.activeElement;
      if (!element) {
        return null;
      }
      const style = window.getComputedStyle(element);
      return {
        tag: element.tagName.toLowerCase(),
        text: (element.textContent ?? '').trim().slice(0, 40),
        id: element.id || null,
        outlineStyle: style.outlineStyle,
        outlineWidth: style.outlineWidth,
      };
    });
    sequence.push(focused);
    await page.keyboard.press('Tab');
  }

  const visible = sequence.filter((entry) => entry !== null);
  const firstIsSkipLink =
    visible.length > 0 && /skip/i.test(visible[0].text ?? '') && visible[0].tag === 'a';

  return { sequence: visible, firstIsSkipLink };
}

// ------------------------------------------------------------- verdict

function buildVerdict() {
  const blockers = [];
  const warnings = [];

  const consoleErrors = results.consoleErrors.filter(
    (entry) => !/favicon|ResizeObserver loop/i.test(entry.text ?? ''),
  );
  const networkFailures = results.networkFailures.filter(
    (entry) => !/favicon/i.test(entry.url ?? ''),
  );

  if (consoleErrors.length > 0) {
    blockers.push(`${consoleErrors.length} console error(s) during the navigation.`);
  }
  if (networkFailures.length > 0) {
    blockers.push(`${networkFailures.length} failed network request(s).`);
  }

  const violations = results.accessibility.flatMap((entry) => entry.violations);
  const serious = violations.filter((v) => v.impact === 'critical' || v.impact === 'serious');
  if (serious.length > 0) {
    blockers.push(`${serious.length} accessibility violation(s) of serious or critical impact.`);
  } else if (violations.length > 0) {
    warnings.push(`${violations.length} accessibility violation(s) of moderate or minor impact.`);
  }

  const failedChecks = results.interactions.filter((check) => !check.passed);
  if (failedChecks.length > 0) {
    blockers.push(`${failedChecks.length} interaction check(s) failed.`);
  }

  const vitalsFailures = results.smoke.filter((entry) => entry.vitalsFailures.length > 0);
  if (vitalsFailures.length > 0) {
    warnings.push(
      `${vitalsFailures.length} page(s) exceed a Core Web Vitals threshold.`,
    );
  }

  const overflowFailures = results.visual.filter((entry) =>
    entry.viewports.some((viewport) => viewport.overflow.horizontalOverflow),
  );
  if (overflowFailures.length > 0) {
    warnings.push(
      `${overflowFailures.length} page(s) present a horizontal overflow at a small viewport.`,
    );
  }

  let verdict = 'SHIP';
  if (blockers.length > 0) {
    verdict = 'DO NOT SHIP';
  } else if (warnings.length > 0) {
    verdict = 'SHIP WITH FIXES';
  }

  const notes = [
    `${results.expectedOutcomes.length} expected outcome(s) recorded (responses the scenarios ask for on purpose).`,
    `${results.navigationAborts.length} request(s) cancelled by a navigation (logout / crawl), not a defect.`,
  ];

  return { verdict, blockers, warnings, notes };
}

// --------------------------------------------------------------- reporting

function buildReportMarkdown(results, videoWebmPath, videoMp4Path) {
  const { verdict, blockers, warnings, notes } = results.verdict ?? { verdict: 'UNKNOWN', blockers: [], warnings: [], notes: [] };

  const screenshotFiles = fs.existsSync(SCREENSHOT_DIR)
    ? fs.readdirSync(SCREENSHOT_DIR).filter((f) => f.endsWith('.png')).sort()
    : [];

  const lines = [];
  lines.push('# Rapport QA — EmployeeManagement (parcours navigateur réel)');
  lines.push('');
  lines.push(`Généré le : ${new Date(results.finishedAt ?? results.startedAt).toISOString()}`);
  lines.push(`Verdict : **${verdict}**`);
  lines.push('');
  lines.push('## Navigateur');
  lines.push(`- Produit : ${results.browser.product ?? 'n/a'}`);
  lines.push(`- Version : ${results.browser.userAgent ?? 'n/a'}`);
  lines.push(`- Protocole : CDP ${results.browser.protocol ?? 'n/a'}`);
  lines.push(`- Exécutable : ${results.browser.executable ?? 'n/a'}`);
  lines.push(`- Mode : ${results.browser.mode ?? 'n/a'}`);
  lines.push(`- Port CDP : ${results.browser.cdpPort ?? 'n/a'}`);
  lines.push('');
  lines.push('## API / Web');
  lines.push(`- API : ${API_URL}`);
  lines.push(`- Web : ${WEB_URL}`);
  lines.push('');
  lines.push('## Résultat global');
  if (blockers.length > 0) {
    lines.push('### Bloquants');
    for (const b of blockers) {
      lines.push(`- ⛔ ${b}`);
    }
  }
  if (warnings.length > 0) {
    lines.push('### Avertissements');
    for (const w of warnings) {
      lines.push(`- ⚠️ ${w}`);
    }
  }
  if (blockers.length === 0 && warnings.length === 0) {
    lines.push('Aucun bloquant ni avertissement détecté.');
  }
  lines.push('');
  lines.push('### Notes');
  for (const n of notes) {
    lines.push(`- ${n}`);
  }
  lines.push('');

  lines.push('## Phase 1 — Smoke test (Core Web Vitals, erreurs console/réseau)');
  for (const entry of results.smoke) {
    lines.push(`- **${entry.page}** (${entry.route}) : status ${entry.status}, LCP ${entry.vitals.lcp} ms, CLS ${entry.vitals.cls}, INP ${entry.vitals.inp} ms, chargement ${entry.loadMs} ms`);
    if (entry.vitalsFailures.length > 0) {
      for (const f of entry.vitalsFailures) {
        lines.push(`  - ⚠️ ${f}`);
      }
    }
    if (entry.overflow.horizontalOverflow) {
      lines.push(`  - ⚠️ débordement horizontal (document ${entry.overflow.documentWidth} px > viewport ${entry.overflow.viewportWidth} px)`);
    }
  }
  lines.push('');

  lines.push('## Phase 2 — Tests d interaction');
  for (const check of results.interactions) {
    lines.push(`- ${check.passed ? '✓' : '✗'} ${check.name} — ${check.detail}`);
  }
  lines.push('');

  lines.push('## Phase 3 — Régression visuelle (3 points de rupture)');
  for (const entry of results.visual) {
    lines.push(`- **${entry.page}** (${entry.route})`);
    for (const vp of entry.viewports) {
      lines.push(`  - ${vp.viewport} (${vp.width} px) : status ${vp.status}, chargement ${vp.loadMs} ms, CLS ${vp.vitals.cls}`);
      if (vp.overflow.horizontalOverflow) {
        lines.push(`    - ⚠️ débordement horizontal`);
      }
    }
  }
  lines.push('');

  lines.push('## Phase 4 — Accessibilité (axe-core, WCAG 2.2 AA)');
  for (const entry of results.accessibility) {
    lines.push(`- **${entry.page}** (${entry.route}) : ${entry.violations.length} violation(s)`);
    for (const v of entry.violations) {
      lines.push(`  - ⛔ ${v.id} (impact ${v.impact}) — ${v.nodes} node(s) : ${v.targets.join(', ')}`);
    }
    lines.push(`  - Premier élément au clavier : ${entry.keyboard.firstIsSkipLink ? 'lien "skip" détecté' : 'aucun lien "skip"'}`);
  }
  lines.push('');

  lines.push('## Erreurs console détectées');
  if (results.consoleErrors.length > 0) {
    for (const e of results.consoleErrors) {
      lines.push(`- [${e.page ?? '?'}] ${e.text}`);
    }
  } else {
    lines.push('Aucune.');
  }
  lines.push('');

  lines.push('## Erreurs réseau détectées');
  if (results.networkFailures.length > 0) {
    for (const e of results.networkFailures) {
      lines.push(`- [${e.page ?? '?'}] ${e.url} — ${e.reason}`);
    }
  } else {
    lines.push('Aucune.');
  }
  lines.push('');

  lines.push('## Preuves');
  lines.push(`- Vidéo de la session : ${videoWebmPath ? path.basename(videoWebmPath) : 'non produite'}`);
  if (videoMp4Path) {
    lines.push(`- Vidéo (MP4) : ${path.basename(videoMp4Path)}`);
  }
  lines.push(`- Screenshots : ${screenshotFiles.length} fichier(s) dans test-artifacts/screenshots/`);
  for (const f of screenshotFiles.slice(0, 40)) {
    lines.push(`  - screenshots/${f}`);
  }
  if (screenshotFiles.length > 40) {
    lines.push(`  - …et ${screenshotFiles.length - 40} autre(s).`);
  }
  lines.push('');

  lines.push('## Limites assumées');
  lines.push('- Aucune vérification d e-mail réelle côté application : les messages transactionnels sont écrits dans l outbox fichier par défaut (pas de relais SMTP configuré dans ce harness).');
  lines.push('- Certificats TLS auto-signés (validation adoucie uniquement pour le statut de révocation inconnu, CRL/OCSP inaccessibles depuis cette machine).');
  lines.push('- Sauvegardes limitées à 14 jours sur volume local.');
  lines.push('- Clé JWT de secours en développement uniquement.');
  lines.push('- VideoDB indisponible (VIDEO_DB_API_KEY non fournie, non gérée par l agent) : pas d indexation/recherche vidéo ni liens de preuve VideoDB.');
  lines.push('- Remotion absent du projet : pas de montage Remotion ; la vidéo repose sur l enregistrement .webm/.mp4 de Playwright.');
  lines.push('- Docker absent de la machine : images Docker, stack compose et smoke test CI non construits localement (exécutés par la CI).');
  lines.push('');
  lines.push('---');
  lines.push('Ce rapport a été généré par le banc CDP réel Chrome (`tests/e2e/browser-qa/run-browser-qa.mjs`, backlog item #30).');

  return lines.join('\n');
}

// ---------------------------------------------------------------- main

async function main() {
  fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });
  fs.mkdirSync(VIDEO_DIR, { recursive: true });

  const dataDirectory = await startServers();
  const { profileDirectory } = await launchChrome();

  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${CDP_PORT}`);
  // Un contexte dédié avec enregistrement vidéo (toute la session est filmée).
  const context = await browser.newContext({
    recordVideo: { dir: VIDEO_DIR, size: { width: 1440, height: 900 } },
  });

  // The Blazor client reads its configuration from `wwwroot/appsettings.json`,
  // which points to the default development API (port 5280). The harness runs
  // on dedicated ports, so the configuration is rewritten on the fly instead of
  // modifying the versioned file.
  await context.route('**/appsettings.json', async (route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        ApiBaseUrl: `${API_URL}/`,
        DemoCredentials: { Enabled: false, Username: '', Password: '' },
      }),
    });
  });

  // Performance observers injected before any navigation.
  await context.addInitScript(() => {
    window.__qaVitals = { lcp: 0, cls: 0, inp: 0, shifts: [] };
    try {
      new PerformanceObserver((list) => {
        for (const entry of list.getEntries()) {
          window.__qaVitals.lcp = entry.startTime;
        }
      }).observe({ type: 'largest-contentful-paint', buffered: true });
    } catch {
      // The observer is not supported: the metric stays at 0.
    }
    try {
      new PerformanceObserver((list) => {
        for (const entry of list.getEntries()) {
          if (!entry.hadRecentInput) {
            window.__qaVitals.cls += entry.value;
            window.__qaVitals.shifts.push({
              value: Number(entry.value.toFixed(4)),
              startTime: Math.round(entry.startTime),
            });
          }
        }
      }).observe({ type: 'layout-shift', buffered: true });
    } catch {
      // The observer is not supported.
    }
    try {
      new PerformanceObserver((list) => {
        for (const entry of list.getEntries()) {
          window.__qaVitals.inp = Math.max(window.__qaVitals.inp, entry.duration);
        }
      }).observe({ type: 'event', buffered: true, durationThreshold: 16 });
    } catch {
      // The observer is not supported.
    }
  });

  // ---------------------------------------------------------- phase 1
  log('Phase 1 — smoke test on the public pages');
  for (const target of PUBLIC_PAGES) {
    const { perViewport, videoPath } = await inspectPage(context, target);
    const vitalsFailures = [];
    if (perViewport[0].vitals.lcp > VITAL_THRESHOLDS.lcp) {
      vitalsFailures.push(`LCP ${perViewport[0].vitals.lcp} ms > ${VITAL_THRESHOLDS.lcp} ms`);
    }
    if (perViewport[0].vitals.cls * 100 > VITAL_THRESHOLDS.cls) {
      vitalsFailures.push(`CLS ${perViewport[0].vitals.cls} > ${VITAL_THRESHOLDS.cls / 100}`);
    }
    results.smoke.push({ page: target.name, route: target.route, ...perViewport[0], vitalsFailures, videoPath });
    log(`  ${target.name}: LCP ${perViewport[0].vitals.lcp} ms, CLS ${perViewport[0].vitals.cls}`);
  }

  // ---------------------------------------------------------- phase 2
  log('Phase 2 — interaction tests');
  const { checks, videoPath: interactionVideoPath } = await testInteractions(context);
  results.interactions = checks;

  // The logout above closed the session: sign in again so the protected pages
  // can be inspected. The session lives in the localStorage of the default
  // context, which is shared by every page of that context.
  const authPage = await context.newPage();
  await performLogin(authPage);
  await authPage.close();
  log('Session restored for the protected pages.');

  log('Phase 1 (continued) — smoke test on the protected pages');
  for (const target of AUTHENTICATED_PAGES) {
    const { perViewport, videoPath } = await inspectPage(context, target);
    const vitalsFailures = [];
    if (perViewport[0].vitals.lcp > VITAL_THRESHOLDS.lcp) {
      vitalsFailures.push(`LCP ${perViewport[0].vitals.lcp} ms > ${VITAL_THRESHOLDS.lcp} ms`);
    }
    if (perViewport[0].vitals.cls * 100 > VITAL_THRESHOLDS.cls) {
      vitalsFailures.push(`CLS ${perViewport[0].vitals.cls} > ${VITAL_THRESHOLDS.cls / 100}`);
    }
    results.smoke.push({ page: target.name, route: target.route, ...perViewport[0], vitalsFailures, videoPath });
    log(`  ${target.name}: LCP ${perViewport[0].vitals.lcp} ms, CLS ${perViewport[0].vitals.cls}`);
  }

  // ---------------------------------------------------------- phase 3
  log('Phase 3 — visual regression at 3 breakpoints');
  for (const target of [...PUBLIC_PAGES.slice(0, 2), ...AUTHENTICATED_PAGES.slice(0, 4)]) {
    const { perViewport, videoPath } = await inspectPage(context, target, {
      withScreenshot: true,
      breakpoints: BREAKPOINTS,
    });
    results.visual.push({ page: target.name, route: target.route, viewports: perViewport });
    log(`  ${target.name}: ${perViewport.length} breakpoints captured`);
  }

  // ---------------------------------------------------------- phase 4
  log('Phase 4 — accessibility audit');
  const keyboardPage = await context.newPage();
  for (const target of [...PUBLIC_PAGES.slice(0, 2), ...AUTHENTICATED_PAGES.slice(0, 4)]) {
    await keyboardPage.goto(`${WEB_URL}${target.route}`, { waitUntil: 'domcontentloaded' });
    await waitForBlazor(keyboardPage);
    await keyboardPage.waitForTimeout(1500);

    const violations = await runAxe(keyboardPage);
    const keyboard = await testKeyboardNavigation(keyboardPage);
    results.accessibility.push({
      page: target.name,
      route: target.route,
      violations,
      keyboard: {
        firstIsSkipLink: keyboard.firstIsSkipLink,
        focusOrder: keyboard.sequence,
      },
    });
    log(`  ${target.name}: ${violations.length} violation(s)`);
  }
  await keyboardPage.close();

  results.finishedAt = new Date().toISOString();
  results.verdict = buildVerdict();

  await browser.close();

  // ------------------------------------------------- video assembly
  const videoFiles = fs.existsSync(VIDEO_DIR)
    ? fs.readdirSync(VIDEO_DIR)
        .filter((f) => f.endsWith('.webm') && !f.startsWith('qa-session') && !f.endsWith('-list.txt'))
        .map((f) => path.join(VIDEO_DIR, f))
        .sort()
    : [];

  let videoWebmPath = null;
  let videoMp4Path = null;

  if (videoFiles.length > 0) {
    const listFile = path.join(VIDEO_DIR, 'concat-list.txt');
    fs.writeFileSync(listFile, videoFiles.map((f) => `file '${f}'`).join('\n'));
    try {
      const concat = spawnSync('ffmpeg', [
        '-f', 'concat', '-safe', '0', '-i', listFile,
        '-c', 'copy', VIDEO_WEBM,
      ], { stdio: 'pipe' });
      if (concat.status === 0 && fs.existsSync(VIDEO_WEBM)) {
        videoWebmPath = VIDEO_WEBM;
        log(`Session video assembled: ${VIDEO_WEBM}`);
        const encode = spawnSync('ffmpeg', [
          '-i', VIDEO_WEBM,
          '-c:v', 'libx264', '-preset', 'fast', '-crf', '23',
          '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-b:a', '128k',
          '-movflags', '+faststart', VIDEO_MP4,
        ], { stdio: 'pipe' });
        if (encode.status === 0 && fs.existsSync(VIDEO_MP4)) {
          videoMp4Path = VIDEO_MP4;
          log(`Session video (MP4): ${VIDEO_MP4}`);
        } else {
          log(`MP4 encoding failed: ${encode.stderr?.toString().split('\n').slice(-3).join(' ') ?? 'unknown'}`);
        }
      } else {
        log(`WebM concat failed: ${concat.stderr?.toString().split('\n').slice(-3).join(' ') ?? 'unknown'}`);
      }
    } catch (error) {
      results.notes.push(`Fusion vidéo impossible : ${error.message}`);
    }
  } else {
    results.notes.push('Aucune vidéo de page n a été produite (enregistrement non disponible).');
  }

  // Nettoyage du fichier de concat intermédiaire.
  const listFile = path.join(VIDEO_DIR, 'concat-list.txt');
  if (fs.existsSync(listFile)) {
    fs.rmSync(listFile, { force: true });
  }

  fs.writeFileSync(REPORT_JSON, JSON.stringify(results, null, 2));
  fs.writeFileSync(REPORT_MD, buildReportMarkdown(results, videoWebmPath, videoMp4Path));
  log(`Report written to ${REPORT_JSON}`);
  log(`Report written to ${REPORT_MD}`);
  log(`Verdict: ${results.verdict.verdict}`);
}

// ------------------------------------------------------------- teardown

function stopEverything() {
  for (const child of children) {
    try {
      child.kill('SIGKILL');
    } catch {
      // The process is already gone.
    }
  }
}

process.on('exit', stopEverything);
process.on('SIGINT', () => {
  stopEverything();
  process.exit(130);
});

main()
  .then(() => {
    stopEverything();
    process.exit(results.verdict?.verdict === 'DO NOT SHIP' ? 1 : 0);
  })
  .catch((error) => {
    console.error('[browser-qa] FAILED:', error);
    stopEverything();
    process.exit(2);
  });
