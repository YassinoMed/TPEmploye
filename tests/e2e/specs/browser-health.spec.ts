import { expect, test, type Page } from '@playwright/test';

/**
 * Real-browser verification (#30).
 *
 * Chrome DevTools MCP is not available in the development environment, so the
 * same verification is driven through a real Chromium instance and the Chrome
 * DevTools Protocol (CDP): console errors, uncaught JavaScript exceptions,
 * failed network requests, 5xx responses and runtime performance metrics are
 * collected for every representative page. A full-page screenshot is attached
 * to the Playwright report as visual evidence.
 *
 * The browser console is expected to stay silent: an error would mean that a
 * page rendered while a request failed, a component crashed, or a resource is
 * missing.
 */

type Target = {
  name: string;
  url: string;
  heading: boolean;
};

const targets: Target[] = [
  { name: 'login', url: '/login', heading: false },
  { name: 'home', url: '/', heading: true },
  { name: 'employees', url: '/EmployeeList', heading: true },
  { name: 'employee-details', url: '/EmployeeDetails/1', heading: true },
  { name: 'departments', url: '/DepartmentList', heading: true },
  { name: 'department-details', url: '/DepartmentDetails/1', heading: true },
  { name: 'reports', url: '/reports', heading: true },
  { name: 'audit', url: '/audit', heading: true },
  { name: 'users', url: '/UserList', heading: true },
  { name: 'trash', url: '/EmployeeTrash', heading: true },
  { name: 'change-password', url: '/ChangePassword', heading: true },
];

/**
 * Navigation aborts the requests of the page that is left behind: those
 * cancellations are expected and must not be reported as failures.
 */
function isCancelledRequest(errorText: string): boolean {
  return errorText.includes('ERR_ABORTED') || errorText.includes('NS_BINDING_ABORTED');
}

async function waitForApplication(page: Page, target: Target): Promise<void> {
  if (target.heading) {
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible({ timeout: 20_000 });
  } else {
    await expect(page.locator('#username')).toBeVisible({ timeout: 20_000 });
  }

  // Let the Blazor components finish their API calls before the screenshot and
  // the console inspection.
  await page.waitForLoadState('networkidle', { timeout: 20_000 }).catch(() => undefined);
}

test.describe('Real-browser verification', () => {
  test('every page renders in Chromium without console or network errors', async ({
    page,
    browserName,
  }, testInfo) => {
    test.skip(browserName !== 'chromium', 'The DevTools protocol is only available in Chromium.');

    const context = page.context();
    const cdp = await context.newCDPSession(page);
    await cdp.send('Runtime.enable');
    await cdp.send('Log.enable');
    await cdp.send('Network.enable');
    await cdp.send('Performance.enable');

    const consoleErrors: string[] = [];
    const cdpErrors: string[] = [];
    const pageErrors: string[] = [];
    const failedRequests: string[] = [];
    const serverErrors: string[] = [];
    const metrics: Record<string, Record<string, number>> = {};
    let activeTarget = 'startup';

    page.on('console', (message) => {
      if (message.type() !== 'error') {
        return;
      }

      consoleErrors.push(`[${activeTarget}] ${message.text()}`);
    });

    page.on('pageerror', (exception) => {
      pageErrors.push(`[${activeTarget}] ${exception.message}`);
    });

    page.on('requestfailed', (request) => {
      const errorText = request.failure()?.errorText ?? 'unknown failure';
      if (isCancelledRequest(errorText)) {
        return;
      }

      failedRequests.push(`[${activeTarget}] ${request.method()} ${request.url()} (${errorText})`);
    });

    page.on('response', (response) => {
      if (response.status() >= 500) {
        serverErrors.push(`[${activeTarget}] HTTP ${response.status()} ${response.url()}`);
      }
    });

    cdp.on('Log.entryAdded', ({ entry }) => {
      if (entry.level !== 'error') {
        return;
      }

      cdpErrors.push(`[${activeTarget}] ${entry.source}: ${entry.text}`);
    });

    for (const target of targets) {
      activeTarget = target.name;

      const response = await page.goto(target.url, { waitUntil: 'domcontentloaded' });
      expect(response, `${target.url} should return an HTTP response`).not.toBeNull();
      expect(response!.status(), `${target.url} should not return an error status`).toBeLessThan(400);

      await waitForApplication(page, target);

      const performance = await cdp.send('Performance.getMetrics');
      metrics[target.name] = Object.fromEntries(
        performance.metrics.map((metric) => [metric.name, metric.value]),
      );

      await testInfo.attach(`screenshot-${target.name}.png`, {
        body: await page.screenshot({ fullPage: true }),
        contentType: 'image/png',
      });
    }

    const browserVersion = context.browser()?.version() ?? 'unknown';
    const report = {
      browser: `Chromium ${browserVersion}`,
      protocol: 'Chrome DevTools Protocol (Playwright CDP session)',
      targets: targets.map((target) => target.url),
      consoleErrors,
      cdpErrors,
      pageErrors,
      failedRequests,
      serverErrors,
      metrics,
    };

    await testInfo.attach('browser-verification.json', {
      body: Buffer.from(JSON.stringify(report, null, 2)),
      contentType: 'application/json',
    });

    expect(pageErrors, 'Uncaught JavaScript exceptions').toEqual([]);
    expect(serverErrors, 'HTTP 5xx responses').toEqual([]);
    expect(failedRequests, 'Failed network requests').toEqual([]);
    expect(cdpErrors, 'Browser log errors reported through CDP').toEqual([]);
    expect(consoleErrors, 'Browser console errors').toEqual([]);
  });
});
