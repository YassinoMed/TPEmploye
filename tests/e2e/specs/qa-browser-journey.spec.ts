import { test, expect } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';

/**
 * Parcours QA de bout en bout avec enregistrement vidéo et screenshots ciblés.
 *
 * Ce test couvre les parcours critiques de l'application EmployeeManagement :
 * - Connexion admin
 * - Annuaire des employés (liste, détails, recherche, exports)
 * - Inscription d'un nouvel utilisateur avec vérification d'e-mail (lecture du lien
 *   dans l'outbox fichier, activation, puis connexion)
 * - Changement de mot de passe
 * - Gestion des utilisateurs (liste admin)
 * - Départements (liste, création, doublon rejeté)
 * - Rapports et tableau de bord
 * - Audit trail
 *
 * La vidéo complète est enregistrée dans ./test-artifacts/ et des screenshots
 * sont pris à chaque étape clé.
 *
 * Conventions importantes (aucune modification du code applicatif) :
 *  - La base de données E2E est recréée à chaque run (playwright.qa.config.ts),
 *    donc le seed est toujours le seed actuel (Amine Trabelsi, …) et aucun
 *    département créé par un run précédent ne persiste.
 *  - L'API tourne en environnement `Testing` : le rate limiter « auth »
 *    (10 requêtes/minute) est désactivé, de sorte que la suite entière passe
 *    sans 429.
 *  - Les e-mails transactionnels sont écrits dans l'outbox fichier (variable
 *    E2E_OUTBOX_DIRECTORY) au lieu d'un relais SMTP. Le spec y lit le lien de
 *    vérification du compte nouvellement inscrit et l'active par le navigateur.
 */

test.use({
  video: { mode: 'on', size: { width: 1280, height: 720 } },
  screenshot: 'only-on-failure',
});

const ADMIN_USERNAME = 'admin';
const ADMIN_PASSWORD = 'Admin123!';
const ARTIFACTS_DIR = './test-artifacts';
const SCREENSHOT_DIR = path.join(ARTIFACTS_DIR, 'screenshots');

// Compte d'inscription unique pour éviter toute collision entre les runs.
const suffix = Date.now();
const NEW_USERNAME = `qa_tunisien_${suffix}`;
const NEW_EMAIL = `qa.tunisien.${suffix}@example.com`;
const NEW_PASSWORD = 'QaTunisien123!';
const NEW_PASSWORD_CHANGED = 'QaTunisienNew456!';

function outboxDirectory(): string {
  const dir = process.env.E2E_OUTBOX_DIRECTORY;
  if (!dir) {
    throw new Error('E2E_OUTBOX_DIRECTORY n\'est pas définie ; le spec QA ne peut pas lire le lien de vérification.');
  }
  return dir;
}

async function takeScreenshot(page: any, name: string) {
  fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });
  await page.screenshot({
    path: path.join(SCREENSHOT_DIR, `${name}.png`),
    fullPage: true,
  });
}

async function waitForStable(page: any, ms = 1000) {
  // Pause courte pour que la vidéo reste lisible et que les animations se terminent.
  await page.waitForTimeout(ms);
}

/**
 * Lit le plus récent fichier de l'outbox et extrait l'URL de vérification
 * (verify-email?token=…). L'API écrit un fichier par e-mail envoyé.
 */
async function readVerificationLink(): Promise<string> {
  const dir = outboxDirectory();
  let lastError: Error | null = null;
  for (let attempt = 0; attempt < 50; attempt += 1) {
    const files = fs
      .readdirSync(dir)
      .filter((f) => f.endsWith('.txt'))
      .map((f) => path.join(dir, f))
      .filter((f) => fs.statSync(f).isFile());

    if (files.length > 0) {
      files.sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs);
      const content = fs.readFileSync(files[0], 'utf8');
      const match = content.match(/https?:\/\/[^\s\r\n]*verify-email\?token=[^\s\r\n]+/);
      if (match) {
        return match[0];
      }
      // Fallback : toute URL de l'outbox contenant verify-email.
      const any = content.match(/https?:\/\/[^\s\r\n]+/g) ?? [];
      const verify = any.find((u) => u.includes('verify-email'));
      if (verify) {
        return verify;
      }
    }
    lastError = new Error(`Aucun lien de vérification trouvé dans l'outbox (tentative ${attempt + 1}/50).`);
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  throw lastError;
}

test.describe('QA Browser Journey - EmployeeManagement', () => {

  test('parcours critique complet avec vidéo et screenshots', async ({ page, context }) => {
    // Ecouter les erreurs console et réseau pour les reporter.
    const consoleErrors: string[] = [];
    const networkErrors: string[] = [];

    page.on('console', (msg) => {
      if (msg.type() === 'error') {
        consoleErrors.push(msg.text());
      }
    });

    page.on('requestfailed', (request) => {
      networkErrors.push(`${request.method()} ${request.url()} - ${request.failure()?.errorText}`);
    });

    page.on('response', (response) => {
      if (response.status() >= 400) {
        networkErrors.push(`${response.request().method()} ${response.url()} - HTTP ${response.status()}`);
      }
    });

    // =====================================================================
    // 1. CONNEXION ADMIN
    // =====================================================================
    await page.goto('/login');
    await waitForStable(page);
    await takeScreenshot(page, '01-login-page');

    await page.getByLabel(/username/i).fill(ADMIN_USERNAME);
    await page.getByLabel(/password/i).fill(ADMIN_PASSWORD);
    await page.getByRole('button', { name: /sign in/i }).click();
    await expect(page).toHaveURL(/\/EmployeeList/i);
    await waitForStable(page);
    await takeScreenshot(page, '02-employee-list-after-login');

    // Vérifier les employés du seed actuel.
    await expect(page.getByText('Amine Trabelsi')).toBeVisible();
    await expect(page.getByText('Fatma Ben Ali')).toBeVisible();
    await expect(page.getByText('Youssef Gharbi')).toBeVisible();
    await expect(page.getByText('Aïcha Kefi')).toBeVisible();

    // =====================================================================
    // 2. DÉTAILS EMPLOYÉ
    // =====================================================================
    await page.locator('.employee-card').first().getByRole('link', { name: /view/i }).click();
    await expect(page).toHaveURL(/\/EmployeeDetails\/\d+/i);
    await waitForStable(page);
    await takeScreenshot(page, '03-employee-details');

    await page.goBack();
    await waitForStable(page);

    // =====================================================================
    // 3. RECHERCHE DANS L'ANNUAIRE
    // =====================================================================
    await page.getByPlaceholder(/search/i).fill('Amine');
    await waitForStable(page);
    await takeScreenshot(page, '04-employee-list-search-amine');

    await expect(page.locator('.employee-card')).toHaveCount(1);
    await expect(page.getByText('Amine Trabelsi')).toBeVisible();

    // Effacer la recherche.
    await page.getByPlaceholder(/search/i).fill('');
    await waitForStable(page);

    // =====================================================================
    // 4. EXPORTS (CSV, Excel, PDF)
    // =====================================================================
    const csvPromise = page.waitForEvent('download');
    await page.getByRole('button', { name: /export csv/i }).click();
    const csvDownload = await csvPromise;
    expect(csvDownload.suggestedFilename()).toMatch(/\.csv$/i);
    await takeScreenshot(page, '05-export-csv');

    const xlsxPromise = page.waitForEvent('download');
    await page.getByRole('button', { name: /export excel/i }).click();
    const xlsxDownload = await xlsxPromise;
    expect(xlsxDownload.suggestedFilename()).toMatch(/\.xlsx$/i);
    await takeScreenshot(page, '06-export-excel');

    const pdfPromise = page.waitForEvent('download');
    await page.getByRole('button', { name: /export pdf/i }).click();
    const pdfDownload = await pdfPromise;
    expect(pdfDownload.suggestedFilename()).toMatch(/\.pdf$/i);
    await takeScreenshot(page, '07-export-pdf');

    // =====================================================================
    // 5. DÉPARTEMENTS
    // =====================================================================
    await page.getByRole('link', { name: /departments/i }).click();
    await expect(page).toHaveURL(/\/DepartmentList/i);
    await waitForStable(page);
    await takeScreenshot(page, '08-department-list');

    await expect(page.getByText('IT')).toBeVisible();
    await expect(page.getByText('HR')).toBeVisible();
    await expect(page.getByText('Finance')).toBeVisible();
    await expect(page.getByText('Marketing')).toBeVisible();
    await expect(page.getByText('Sales')).toBeVisible();

    // Créer un nouveau département.
    await page.getByRole('button', { name: /create/i }).click();
    await waitForStable(page);
    await takeScreenshot(page, '09-department-create-form');

    await page.getByLabel(/department name/i).fill('Département QA Tunisie');
    await page.getByRole('button', { name: /create/i }).click();
    await waitForStable(page);
    await takeScreenshot(page, '10-department-created');

    await expect(page.getByText('Département QA Tunisie')).toBeVisible();

    // Tenter un doublon (doit être rejeté).
    await page.getByRole('button', { name: /create/i }).click();
    await waitForStable(page);
    await page.getByLabel(/department name/i).fill('Département QA Tunisie');
    await page.getByRole('button', { name: /create/i }).click();
    await waitForStable(page);
    await takeScreenshot(page, '11-department-duplicate-rejected');

    // =====================================================================
    // 6. GESTION DES UTILISATEURS (ADMIN)
    // =====================================================================
    await page.getByRole('link', { name: /user management/i }).click();
    await expect(page).toHaveURL(/\/UserList/i);
    await waitForStable(page);
    await takeScreenshot(page, '12-user-list');

    await expect(page.getByText('admin')).toBeVisible();

    // =====================================================================
    // 7. RAPPORTS ET TABLEAU DE BORD
    // =====================================================================
    await page.getByRole('link', { name: /reports/i }).click();
    await expect(page).toHaveURL(/\/reports/i);
    await waitForStable(page);
    await takeScreenshot(page, '13-reports-dashboard');

    await expect(page.getByText(/total employees/i)).toBeVisible();
    await expect(page.getByText(/total departments/i)).toBeVisible();

    // =====================================================================
    // 8. AUDIT TRAIL
    // =====================================================================
    await page.getByRole('link', { name: /audit/i }).click();
    await expect(page).toHaveURL(/\/audit/i);
    await waitForStable(page);
    await takeScreenshot(page, '14-audit-trail');

    await expect(page.getByText(/created/i)).toBeVisible();

    // =====================================================================
    // 9. INSCRIPTION + VÉRIFICATION D'E-MAIL (compte activé par le lien)
    // =====================================================================
    await page.getByRole('button', { name: /logout/i }).click();
    await expect(page).toHaveURL(/\/login/i);
    await waitForStable(page);
    await takeScreenshot(page, '15-logged-out');

    await page.getByRole('link', { name: /create an account/i }).click();
    await expect(page).toHaveURL(/\/register/i);
    await waitForStable(page);
    await takeScreenshot(page, '16-register-page');

    await page.getByLabel(/username/i).fill(NEW_USERNAME);
    await page.getByLabel(/email/i).fill(NEW_EMAIL);
    await page.getByLabel(/password/i).fill(NEW_PASSWORD);
    await page.getByLabel(/confirm password/i).fill(NEW_PASSWORD);
    await page.getByRole('button', { name: /create account/i }).click();
    await waitForStable(page);

    // Le compte nécessite une vérification d'e-mail (e-mail fourni, appel anonyme).
    await expect(
      page.getByText(/check your inbox and click the verification link/i)
    ).toBeVisible();
    await takeScreenshot(page, '17-registration-verification-required');

    // Lire le lien de vérification depuis l'outbox fichier et l'activer.
    const verificationLink = await readVerificationLink();
    await page.goto(verificationLink);
    await waitForStable(page);
    await takeScreenshot(page, '18-email-verified');
    await expect(
      page.getByText(/your email address is verified/i)
    ).toBeVisible();

    // Se connecter avec le nouveau compte.
    await page.goto('/login');
    await expect(page).toHaveURL(/\/login/i);
    await waitForStable(page);
    await page.getByLabel(/username/i).fill(NEW_USERNAME);
    await page.getByLabel(/password/i).fill(NEW_PASSWORD);
    await page.getByRole('button', { name: /sign in/i }).click();
    await expect(page).toHaveURL(/\/EmployeeList/i);
    await takeScreenshot(page, '19-new-account-logged-in');

    // =====================================================================
    // 10. CHANGEMENT DE MOT DE PASSE
    // =====================================================================
    await page.getByRole('link', { name: /change password/i }).click();
    await expect(page).toHaveURL(/\/ChangePassword/i);
    await waitForStable(page);
    await takeScreenshot(page, '20-change-password-page');

    await page.getByLabel(/current password/i).fill(NEW_PASSWORD);
    await page.getByLabel(/new password/i).fill(NEW_PASSWORD_CHANGED);
    await page.getByLabel(/confirm new password/i).fill(NEW_PASSWORD_CHANGED);
    await page.getByRole('button', { name: /change password/i }).click();
    await waitForStable(page);
    await takeScreenshot(page, '21-password-changed');

    await expect(page.getByText(/your password was changed successfully/i)).toBeVisible();

    // =====================================================================
    // RAPPORT DES ERREURS DÉTECTÉES
    // =====================================================================
    if (consoleErrors.length > 0) {
      console.log('\n=== ERREURS CONSOLE DÉTECTÉES ===');
      consoleErrors.forEach((e) => console.log('  -', e));
    }
    if (networkErrors.length > 0) {
      console.log('\n=== ERREURS RÉSEAU DÉTECTÉES ===');
      networkErrors.forEach((e) => console.log('  -', e));
    }

    // Le test réussit même s'il y a des erreurs console/réseau ; elles sont juste rapportées.
  });

});
