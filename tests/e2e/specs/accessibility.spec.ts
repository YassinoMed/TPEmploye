import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

/**
 * Automated accessibility audit (WCAG 2.2 Level AA) driven by axe-core.
 * The build already enforces the accessibility rules that matter for this
 * application, so the audit must report no violation of the checked rules.
 */
const checkedTags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

async function analyse(page: import('@playwright/test').Page): Promise<void> {
  const results = await new AxeBuilder({ page }).withTags(checkedTags).analyze();

  const violations = results.violations.map((violation) => ({
    id: violation.id,
    impact: violation.impact,
    help: violation.help,
    nodes: violation.nodes.map((node) => node.target.join(' ')),
  }));

  expect(violations, JSON.stringify(violations, null, 2)).toEqual([]);
}

const publicPages = [
  { name: 'login', url: '/login' },
  { name: 'register', url: '/register' },
];

const protectedPages = [
  { name: 'home', url: '/' },
  { name: 'employee list', url: '/EmployeeList' },
  { name: 'department list', url: '/DepartmentList' },
  { name: 'reports', url: '/reports' },
  { name: 'audit trail', url: '/audit' },
  { name: 'user management', url: '/UserList' },
];

test.describe('Automated accessibility audit', () => {
  for (const target of publicPages) {
    test(`${target.name} has no detectable WCAG 2.2 AA violation`, async ({ page }) => {
      await page.goto(target.url);
      await expect(page.locator('body')).toBeVisible();
      await analyse(page);
    });
  }

  for (const target of protectedPages) {
    test(`${target.name} has no detectable WCAG 2.2 AA violation`, async ({ page }) => {
      await page.goto(target.url);
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
      await analyse(page);
    });
  }

  test('keyboard navigation reaches the primary action of the login form', async ({ page }) => {
    await page.goto('/login');
    await expect(page.getByLabel(/username/i)).toBeVisible();

    // The skip link and the navigation menu come first in the DOM, then the
    // username and password fields of the login card.
    const focusedIds: string[] = [];
    for (let press = 0; press < 25; press += 1) {
      await page.keyboard.press('Tab');
      focusedIds.push(await page.evaluate(() => document.activeElement?.id ?? ''));
    }

    expect(focusedIds).toContain('username');
    expect(focusedIds).toContain('password');
  });
});
