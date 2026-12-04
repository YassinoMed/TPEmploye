# EmployeeManagement — Atelier 10 ASP.NET Core Blazor WebAssembly

Application pédagogique de gestion des employés réalisée dans le cadre de l'**Atelier 10 : Le Framework ASP.NET Blazor** (`.NET 7.0`), avec un client **Blazor WebAssembly**, une **ASP.NET Core Web API** sécurisée par JWT, une persistance **SQLite** via Entity Framework Core (avec **migrations versionnées**), des **exports CSV / XLSX / PDF**, une **interface d'audit**, un **versioning d'API**, des **health checks**, de l'**observabilité** (Serilog + métriques), des **erreurs normalisées en `ProblemDetails` (RFC 7807)**, un **déploiement TLS** (API + reverse proxy nginx), une **base SQLite en mode WAL avec sauvegarde automatisée**, une **conteneurisation Docker** avec **pipeline CI/CD**, et une suite de **222 tests .NET** et **31 tests de bout en bout Playwright** (dont une vérification navigateur réelle via Chromium/CDP) avec audit **axe-core**.

---

## 1. Implemented Features

> Périmètre de référence de l'atelier. Les fonctionnalités manquantes identifiées puis implémentées sont décrites au [§2](#2-missing-features-comblées-depuis) ; en particulier, l'API Departments est depuis passée de la lecture seule au CRUD complet.

| Area | Features |
|------|----------|
| API (Employees) | Full CRUD: List, Get by ID, Create, Update, soft Delete + trash (restore/purge/empty), Upload/Delete photo, server-side sorting & pagination, CSV/XLSX/PDF export |
| API (Departments) | Full CRUD: List, Get by ID, Create, Update, Delete, headcount, CSV/XLSX/PDF export |
| API (Users) | Admin-only user management: list, create, role update, password reset, delete |
| API (Reports) | Dashboard, department/gender breakdown, period filter, CSV/XLSX/PDF export |
| API (Auth) | Registration with optional email verification, sign-in, rotating refresh tokens (15 min access / 7 days refresh), logout/all-session revocation, password change, password reset by email link, token reuse detection |
| API (Audit) | Paginated/filterable audit trail, distinct filters, CSV export, authentication events (login success/failure, logout, token reuse), configurable retention with daily purge |
| API (Platform) | API versioning (`/api/v1/...` + legacy `/api/...`), health checks (`/health`, `/health/live`, `/health/ready`), Prometheus metrics (`/metrics`), Serilog console + rolling file, RFC 7807 `ProblemDetails` on every error, HTTPS redirection + HSTS |
| Web UI (Blazor) | Employee List (cards, search with debounce, sort, pagination, export CSV/Excel/PDF), Add/Edit Employee form (photo upload), Employee Details, Department List + Details, Reports with charts, User Management, Audit Trail, Register, Change Password, Trash, confirmation modals |
| Data | SQLite + EF Core **versioned migrations** (`InitialCreate`, `AddAuthenticationLifecycle`) with automatic baseline of legacy databases, 5 seeded departments (IT, HR, Finance, Marketing, Sales), 4 demo employees with avatar images, optimistic concurrency (`Version`), soft delete (`IsDeleted`), **WAL mode** + automated backups |
| Photo Management | Upload (JPG/PNG/WebP, max 2MB), automatic resize (512px), thumbnails (128px), committed thumbnails for the seeded SVG portraits, replace, remove, orphan cleanup |
| Email | Pluggable sender: SMTP when `MAIL_HOST` (or `Email:Host`) is set, otherwise a file outbox (`logs/outbox`) so verification/reset flows work offline. A plain `dotnet run` automatically loads the untracked `.env` file; real environment variables and command-line arguments keep precedence |
| Quality | 222 xUnit tests (including 47 bUnit UI tests, 13 platform hardening tests and 45 SMTP/configuration tests), 31 Playwright E2E tests (including a Chromium/CDP real-browser verification), axe-core WCAG 2.2 AA audit, **coverage threshold enforced at 55 % lines**, Dockerfiles + docker-compose (TLS, certificates, backup service), GitHub Actions CI |

---

## 2. Missing Features (comblées depuis)

> Analyse d'écart entre le périmètre initial du §1 et l'application livrée. Les fonctionnalités manquantes sont listées dans leur ordre de réalisation, avec la solution apportée et leur statut final.

| # | Fonctionnalité manquante | Implémentation apportée | Points d'entrée | Statut |
|---|--------------------------|-------------------------|-----------------|--------|
| 1 | CRUD des départements (API en lecture seule) | Création, modification et suppression ; suppression refusée (`400`) si des employés y sont rattachés. | `POST/PUT/DELETE /api/departments`, `/DepartmentList`, `/editdepartment/{id}` | ✅ |
| 2 | Recherche, filtres et pagination | Recherche par nom ou email, filtre par département, pagination serveur (`PagedResult<T>`), tailles de page 5/10/25/50. | `GET /api/employees?searchTerm=&departmentId=&pageNumber=&pageSize=` | ✅ |
| 3 | Authentification et autorisation JWT (API) | Login/inscription, JWT d'accès de 15 minutes + refresh token rotatif de 7 jours, révocation (blacklist `jti`, `TokensValidAfter`, familles de refresh), rôles `Admin` et `User`, politiques `AdminOnly` / `UserOrAdmin`. | `POST /api/auth/login`, `POST /api/auth/register`, `/api/auth/refresh`, `/api/auth/logout` | ✅ |
| 4 | Sécurisation du client Blazor | Page de connexion, stockage du token, `AuthenticationStateProvider` personnalisé, `AuthMessageHandler` (Bearer + déconnexion sur `401`), pages `[Authorize]`. | `Login.razor`, `Services/AuthService.cs`, `Auth/` | ✅ |
| 5 | Export CSV / Excel | Export CSV **et XLSX** de la liste filtrée, encodage UTF-8, échappement des guillemets, nom de fichier horodaté ; l'export Excel est produit par **ClosedXML** (chaînes en *shared strings*, jamais en formule). | `GET /api/employees/export?format=csv\|xlsx` (Admin) | ✅ |
| 6 | Validation avancée (unicité email) | Contrôle côté API et pré-contrôle dans le formulaire, validation de la date de naissance (1900 → aujourd'hui), validation binaire des photos. | `GET /api/employees/email-exists`, `EditEmployeeBase.cs` | ✅ |
| 7 | Audit et historique | Table `AuditLogs`, colonnes `CreatedAt/UpdatedAt/CreatedBy/UpdatedBy` sur `Employee` et `Department`, journalisation de toutes les mutations ; **interface Blazor** `/audit` avec filtres et pagination. | `GET /api/audit`, `/api/audit/paged`, `/api/audit/filters`, `/api/audit/export` ; page `/audit` | ✅ |
| 8 | Rapports et tableau de bord | Effectif total, nombre de départements, répartition par département et par genre. | `GET /api/reports/dashboard`, `/departments`, `/genders` ; page `/reports` | ✅ |
| 9 | Internationalisation (EN/FR) | Dictionnaire de traduction côté client, culture persistée dans `localStorage` (`ui_culture`), sélecteur de langue dans le menu. | `ILocalizationService`, `LocalizationService`, `NavMenu.razor` | ✅ |
| 10 | Accessibilité (WCAG 2.x) | Lien d'évitement, landmarks, `aria-label`/`aria-describedby`, `role="status"`/`aria-live`, `:focus-visible`, contraste renforcé. | `MainLayout.razor`, `EmployeeList.razor`, `EditEmployee.razor`, `wwwroot/css/app.css` | ✅ |

### Lot P2 — Fonctionnel (10 points)

| # | Fonctionnalité | Implémentation apportée | Points d'entrée | Statut |
|---|----------------|-------------------------|-----------------|--------|
| 12 | Périmètre des exports | Exports CSV **employés**, **départements** et **rapports** ; neutralisation des formules Excel (`=`, `+`, `-`, `@`) ; PDF via l'impression navigateur (pas de librairie PDF). | `GET /api/employees/export`, `/api/departments/export`, `/api/reports/export` ; boutons d'export + impression sur `/EmployeeList`, `/DepartmentList`, `/reports` | ✅ |
| 14 | Rapports avancés | Graphiques CSS (barres de progression par département et par genre), filtre de période `from`/`to` sur la date de création, export CSV, bouton **Impression / PDF**. | `GET /api/reports/dashboard?from=&to=`, `/api/reports/export` ; page `/reports` | ✅ |
| 15 | UI départements | Recherche, tri (nom A-Z/Z-A, effectif croissant/décroissant), pagination, export CSV, effectif calculé sur les **employés actifs**, page détail avec la liste des membres. | Page `/DepartmentList`, `/DepartmentDetails/{Id}` | ✅ |
| 17 | Inscription (UI) | Formulaire `/register` (règles de mot de passe, confirmation, e-mail obligatoire, messages traduits) + lien depuis `/login` ; un e-mail de vérification est envoyé et la page `/verify-email` active le compte. | Page `/register`, `POST /api/auth/register`, `/verify-email` | ✅ |
| 18 | Gestion des utilisateurs | Écran `/UserList` (admin) : liste, recherche, création de compte, changement de rôle, réinitialisation du mot de passe, suppression. Garde-fous : pas d'auto-suppression, pas d'auto-rétrogradation, conservation d'au moins un admin. | `UsersController`, `IUsersService`/`UsersService` | ✅ |
| 19 | Gestion du mot de passe | Changement authentifié (`/ChangePassword`), réinitialisation par un administrateur et **réinitialisation en libre-service par lien e-mail** (`/forgot-password`, `/reset-password`) ; toutes les sessions existantes sont révoquées. | `POST /api/auth/change-password`, `POST /api/users/{id}/reset-password`, `POST /api/auth/forgot-password`, `POST /api/auth/reset-password` | ✅ |
| 20 | Recherche et tri | Tri serveur paramétrable (`sortBy` / `sortDirection` : id, nom, email, date de naissance, département) avec tie-breaker stable pour une pagination sans trou ni doublon ; recherche **debounce 400 ms**. | `GET /api/employees?sortBy=&sortDirection=` ; `EmployeeListBase.cs` | ✅ |
| 21 | Photos | Redimensionnement à 512 px max, vignette 128 px (`<id>_thumb.png`) utilisée dans les listes, substitution automatique à l'avatar par défaut, endpoint de nettoyage des fichiers orphelins. | `EmployeePhotoService` (ImageSharp 2.1.9), `POST /api/employees/photos/cleanup-orphans` | ✅ |
| 22 | Corbeille | Suppression **logique** (`IsDeleted`, `DeletedAt`), corbeille `/EmployeeTrash`, restauration, suppression définitive, vidage de la corbeille ; les photos sont conservées à la suppression logique et supprimées au vidage. Index unique sur `Email` filtré (`IsDeleted = 0`). | `GET /api/employees/trash`, `POST /api/employees/{id}/restore`, `DELETE /api/employees/{id}/purge`, `POST /api/employees/trash/empty` | ✅ |
| 23 | Concurrence | Colonne `Version` (concurrency token EF) sur `Employee` et `Department`, incrémentée automatiquement à chaque écriture ; une version périmée renvoie `409 Conflict` et l'UI invite à recharger. | `AppDbContext.ApplyVersionIncrement()`, `EmployeeConcurrencyException`, `DepartmentConcurrencyException` | ✅ |

> **Bilan P2** : 10/10 points fonctionnels livrés. État vérifié à la livraison de ce lot : `dotnet build` → **0 avertissement, 0 erreur** ; `dotnet test` → **74/74 réussis** (la suite atteint désormais **222/222**, voir §14).

### Lot P2 — Plateforme et exploitation (9 points)

| # | Fonctionnalité | Implémentation apportée | Points d'entrée | Statut |
|---|----------------|-------------------------|-----------------|--------|
| 11 | Export Excel (.xlsx) | Génération de classeurs **ClosedXML 0.104.2** pour les employés, les départements et les rapports ; une feuille par section, en-têtes figés, largeurs ajustées ; toutes les valeurs sont écrites en *shared strings* (jamais en formule) ⇒ pas d'injection de formule. | `GET /api/{employees,departments,reports}/export?format=xlsx` | ✅ |
| 11b | Export PDF natif | Génération de documents **QuestPDF 2024.3.6** (tableaux paginés, pied de page, polices système) ; l'impression navigateur reste disponible en complément. | `GET /api/{employees,departments,reports}/export?format=pdf` | ✅ |
| 13 | Interface d'audit | Page Blazor `/audit` (admin) : filtres type d'entité / action / utilisateur / période, pagination, export CSV ; endpoints `/api/audit/paged`, `/api/audit/filters`, `/api/audit/export`. | Page `/audit`, `AuditService`, `AuditQueryParameters` | ✅ |
| 26 | Tests de bout en bout | Suite **Playwright 1.65.2** (`tests/e2e`) : authentification, annuaire, départements, rapports, audit, téléchargements CSV/XLSX/PDF ; l'API et le client Blazor sont démarrés automatiquement par la configuration. | `tests/e2e/specs/*.spec.ts` | ✅ |
| 27 | Accessibilité automatisée | Audit **axe-core** (`@axe-core/playwright`) de chaque page publique et protégée contre les règles `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, `wcag22aa` + test de navigation clavier. | `tests/e2e/specs/accessibility.spec.ts` | ✅ |
| 34 | Health checks | `SqliteHealthCheck` (joignabilité de la base) et `PhotoStorageHealthCheck` (répertoire des photos inscriptible) ; endpoints `/health` (tous), `/health/live` (liveness, sans dépendance), `/health/ready` (readiness) au format JSON. | `Health/`, `Program.cs` | ✅ |
| 35 | Versioning d'API | **Asp.Versioning.Mvc 7.1.0** : routes canoniques `/api/v1/{controller}` et alias rétro-compatible `/api/{controller}` ; `AssumeDefaultVersionWhenUnspecified`, lecture de version par segment d'URL ou paramètre `api-version`, groupes Swagger `v1`. | `Program.cs`, attributs `[ApiVersion("1.0")]` sur les 6 contrôleurs | ✅ |
| 36 | Conteneurisation et CI/CD | `Dockerfile` multi-étapes pour l'API (SDK → runtime ASP.NET 7) et pour le client Blazor (SDK → nginx), `.dockerignore`, `docker-compose.yml` (volumes, health checks, dépendance `service_healthy`), workflow **GitHub Actions** (build + tests + couverture, Playwright, images Docker, smoke test compose). | `EmployeeManagement.Api/Dockerfile`, `EmployeeManagement.Web/Dockerfile`, `docker-compose.yml`, `.github/workflows/employee-management-ci.yml` | ✅ |
| 39 | Observabilité | **Serilog 8.0.3** : bootstrap logger, `UseSerilogRequestLogging()`, sortie console + fichier journalisé par jour (14 fichiers conservés), niveaux pilotés par la section `Serilog` d'`appsettings.json` ; **métriques HTTP Prometheus** (`/metrics`) : compteurs de requêtes, d'erreurs 5xx et de durée, par endpoint. | `Program.cs`, `Observability/RequestMetrics.cs`, `appsettings.json` | ✅ |

> **Bilan plateforme** : 9/9 points livrés. État vérifié : `dotnet build` → **0 avertissement, 0 erreur** ; `dotnet test` → **117/117 réussis** ; suite Playwright → **31/31 réussis** (audit axe-core : **0 violation**).

### Lot P2 — Robustesse et exploitation (10 points)

| # | Fonctionnalité | Implémentation apportée | Points d'entrée | Statut |
|---|----------------|-------------------------|-----------------|--------|
| 5 | Cycle de vie du jeton | JWT d'accès 15 min + **refresh token rotatif 7 jours** haché en base et rattaché à une famille ; la **réutilisation** d'un token déjà tourné révoque toute la famille ; blacklist `jti` + horodatage `User.TokensValidAfter` vérifiés à chaque requête ; endpoints `/refresh`, `/logout`, `/logout-all` ; client Blazor : rotation proactive + un seul retry sur `401`. | `TokenService`, `RevokedAccessTokens`, `UserTokens`, `POST /api/auth/refresh\|logout\|logout-all` | ✅ |
| 6 | CORS | Politique `AllowBlazorClient` **sans `AllowAnyOrigin`** : origines lues dans `Cors:AllowedOrigins` (env `Cors__AllowedOrigins`), repli sur la clé historique `AllowedCorsOrigins`, défaut `http://localhost:5281`. | `Configuration/CorsConfiguration.cs`, `Program.cs` | ✅ |
| 9 | Identifiants de démonstration | Section `DemoCredentials` (`Enabled`/`Username`/`Password`) **désactivée par défaut** : aucun compte de démonstration n'est créé et la page `/login` n'affiche aucun identifiant ; le compte administrateur initial passe par `Seed:AdminUsername` / `Seed:AdminPassword`. | `Configuration/SeedSettings.cs`, `Data/DbInitializer.cs`, `Pages/Login.razor` | ✅ |
| 10 | Base versionnée | `employee_management.db` **retiré du suivi git** (`git rm --cached`) ; `.gitignore` étendu (`*.db`, `*.db-shm`, `*.db-wal`, `*.sqlite`, `*.sqlite3`) ; le fichier reste présent sur le disque. | `.gitignore` | ✅ |
| 25 | Couverture UI | **47 tests bUnit** couvrant les 9 pages qui n'étaient couvertes que par Playwright : `Login`, `Register`, `ChangePassword`, `UserList`, `DepartmentList`, `DepartmentDetails`, `EditDepartment`, `Reports`, `Audit` (`BlazorPageTests` + `BlazorAdditionalComponentsTests`, doubles de test partagés : `TestDoubles.cs`). | `tests/EmployeeManagement.Tests/BlazorPageTests.cs`, `BlazorAdditionalComponentsTests.cs` | ✅ |
| 28 | Seuil de couverture | Seuil appliqué via **`coverlet.msbuild` 6.0.0** (le collecteur VSTest ne sait pas faire échouer le build) : **55 % de lignes** au total, exclusions des tests et du code généré ; rapport `cobertura` + `opencover` publié en artefact, résumé injecté dans le résumé de job GitHub. | `EmployeeManagement.Tests.csproj`, `scripts/coverage-summary.py`, workflow CI | ✅ |
| 32 | Migrations EF Core | Deux migrations versionnées (`InitialCreate`, `AddAuthenticationLifecycle`) ; `DatabaseBootstrapper` **baseline** les bases legacy créées par `EnsureCreated` (insertion de l'identifiant de migration puis `MigrateAsync`) ; le WAL est activé après la migration. | `Data/Migrations/`, `Data/DatabaseBootstrapper.cs` | ✅ |
| 33 | `ProblemDetails` | `AddProblemDetails()` + **middleware global d'exceptions** + **filtre global de résultat** : toute erreur devient un `ProblemDetails` RFC 7807 (`application/problem+json`) ; les membres historiques (`error`, `message`, `emailNotVerified`) sont conservés dans les extensions pour ne pas casser le client Blazor ; `BadRequest(ModelState)` devient un `ValidationProblemDetails`. | `Middleware/ProblemDetailsFactory.cs`, `ProblemDetailsResultFilter.cs`, `GlobalExceptionMiddleware.cs` | ✅ |
| 37 | HTTPS et déploiement | Kestrel en TLS (PKCS#12), `UseHsts()` + `UseHttpsRedirection()` (**`/health` exempté** pour les sondes), reverse proxy **nginx** (80 → 301 vers 443, TLS 1.2/1.3, HSTS), certificats auto-signés générés au démarrage de la pile, API et client exposés en `https://`. | `scripts/generate-certificates.sh`, `EmployeeManagement.Web/nginx.conf`, `docker-compose.yml` | ✅ |
| 38 | SQLite : WAL et sauvegarde | PRAGMA `journal_mode=WAL` + `synchronous=NORMAL` + `busy_timeout=30000` appliqués par **intercepteur de connexion** ; sauvegarde par `sqlite3 .backup` (snapshot cohérent même en WAL), bascule de la copie en `journal_mode=DELETE`, contrôle `integrity_check`, compression **gzip**, **rétention 14 jours** ; script de restauration associé. | `Data/SqlitePragmaInterceptor.cs`, `scripts/backup-sqlite.sh`, `scripts/restore-sqlite.sh`, `scripts/backup-loop.sh` | ✅ |

> **Bilan robustesse** : 10/10 points livrés. État vérifié : `dotnet build` → **0 avertissement, 0 erreur** ; `dotnet test` → **222/222 réussis** (117 + 47 bUnit + 13 hardening + 45 SMTP/configuration) ; suite Playwright → **31/31 réussis** ; couverture réelle → **67,16 % de lignes / 60,33 % de branches** (seuil : 55 %).

---

## 3. Reste à développer (non développé / partiel / non vérifié)

> Backlog établi par audit du code au 1er décembre 2026, mis à jour après les corrections. Légende : ✅ **corrigé**, ❌ **non développé**, 🟠 **partiel**, ⚪ **non vérifié**. Priorités : **P0** bloquant avant toute mise en production, **P1** important, **P2** amélioration.

**Synthèse : 0 écart ouvert — dont 0 P0, 0 P1 et 0 P2. Les 2 P0, 8 des 13 P1 d'origine, les 10 points P2 fonctionnels, les 9 points P2 plateforme et les 10 points P2 robustesse ont été corrigés ; le point #30 est vérifié en navigateur réel (voir §3.5).**

> **Lot P2 — Fonctionnel : les 10 points #12, #14, #15, #17, #18, #19, #20, #21, #22 et #23 sont désormais livrés.** Ils sont détaillés au §2 (tableau « Lot P2 »), au §3.2, au §7 (routes API), au §9 (routes UI) et au §10–§14.
>
> **Lot P2 — Plateforme : les 9 points #11, #11b, #13, #26, #27, #34, #35, #36 et #39 sont désormais livrés.** Ils sont détaillés au §2 (tableau « Lot P2 — Plateforme »), au §3.2, au §3.3, au §3.4, au §7 (routes API), au §9 (routes UI), au §14 (tests) et au §15 (Docker / CI).
>
> **Lot P2 — Robustesse : les 10 points #5, #6, #9, #10, #25, #28, #32, #33, #37 et #38 sont désormais livrés.** Ils sont détaillés au §2 (tableau « Lot P2 — Robustesse »), aux §3.1, §3.3, §3.4, §6 (schéma et migrations), §7 (routes API), §14 (tests et couverture), §15 (Docker / CI) et §16–§17.
>
> **Point #30 — vérifié en navigateur réel.** Chrome DevTools MCP n'est pas exposé dans l'environnement de développement ; la vérification est réalisée avec **Chromium (Playwright) et le Chrome DevTools Protocol**, avec captures d'écran, métriques runtime et contrôle des erreurs console, JavaScript, réseau et HTTP 5xx (`tests/e2e/specs/browser-health.spec.ts`).

### 3.1 Sécurité

| # | Élément | État | Détail / impact | Priorité |
|---|---------|-------|-----------------|----------|
| 1 | Inscription avec rôle libre | ✅ | Corrigé : un appelant anonyme obtient toujours le rôle `User` ; seul un administrateur authentifié peut attribuer `Admin`. | — |
| 2 | Politique de mot de passe | ✅ | Corrigé : 8–100 caractères, au moins une lettre et un chiffre, validés par `DataAnnotations` et par `IAuthService.ValidatePassword`. | — |
| 3 | Hachage des mots de passe | ✅ | Corrigé : PBKDF2-SHA256, 100 000 itérations, sel de 16 octets ; les anciens hachages HMAC sont migrés à la connexion. | — |
| 4 | Anti-bruteforce | ✅ | Corrigé : rate limiting fixe de 10 requêtes/minute par IP sur `/api/auth`. | — |
| 5 | Cycle de vie du jeton | ✅ | Corrigé : JWT d'accès de 15 minutes, refresh token rotatif de 7 jours avec détection de réutilisation (révocation de toute la famille), blacklist `jti` et `TokensValidAfter` ; le refresh token est conservé côté client et renouvelé automatiquement. La clé JWT reste à externaliser en production. | — |
| 6 | CORS | ✅ | Corrigé : politique `AllowBlazorClient` **sans `AllowAnyOrigin`** ; origines issues de `Cors:AllowedOrigins` (env `Cors__AllowedOrigins`), repli sur la clé historique `AllowedCorsOrigins`, défaut `http://localhost:5281`. | — |
| 7 | Unicité en base | ✅ | Corrigé : index uniques `NOCASE` sur `Employees.Email` et `Users.Username` ; les violations remontent en `409 Conflict`. | — |
| 8 | Injection de formules CSV | ✅ | Corrigé : `CsvExport.Escape` neutralise les préfixes `=`, `+`, `-`, `@`, tabulation et retour chariot (préfixe `'`) en plus d'échapper les guillemets ; utilisé par les exports employés, départements et rapports. | — |
| 9 | Identifiants de démonstration | ✅ | Corrigé : la section `DemoCredentials` est **désactivée par défaut** (`Enabled = false`) ; aucun compte de démonstration n'est créé et `/login` n'affiche aucun identifiant. L'admin initial passe par `Seed:AdminUsername` / `Seed:AdminPassword`. | — |
| 10 | Données sensibles versionnées | ✅ | Corrigé : `employee_management.db` retiré du suivi git (`git rm --cached`) ; `.gitignore` étendu (`*.db`, `*.db-shm`, `*.db-wal`, `*.sqlite`, `*.sqlite3`). Le fichier reste présent sur le disque. | — |

### 3.2 Fonctionnel

| # | Élément | État | Détail / impact | Priorité |
|---|---------|-------|-----------------|----------|
| 11 | Export Excel (.xlsx) | ✅ | Corrigé : classeurs **ClosedXML** pour les employés, les départements et les rapports ; valeurs en *shared strings* (aucune formule), en-têtes figés. Format demandé via `?format=xlsx` (CSV par défaut, rétro-compatible). | — |
| 11b | Export PDF natif | ✅ | Corrigé : documents **QuestPDF** générés côté serveur (tableaux paginés, pied de page) pour les employés, les départements et les rapports ; format demandé via `?format=pdf`. L'impression navigateur reste disponible en complément. | — |
| 12 | Périmètre des exports | ✅ | Corrigé : exports **CSV / XLSX / PDF** des employés, des départements (`GET /api/departments/export`) et des rapports (`GET /api/reports/export`) ; le CSV neutralise les formules (`=`, `+`, `-`, `@`). | — |
| 13 | Interface d'audit | ✅ | Corrigé : page Blazor `/audit` (admin) avec filtres (type d'entité, action, utilisateur, période), pagination, export CSV ; endpoints `/api/audit/paged`, `/api/audit/filters`, `/api/audit/export`. Les connexions (succès/échec), déconnexions, réinitialisations et détections de réutilisation de jeton sont auditées ; rétention configurable (`Audit:RetentionDays`, 90 jours par défaut) avec purge manuelle (`POST /api/audit/retention/purge`) et purge quotidienne planifiée. | — |
| 14 | Rapports | ✅ | Corrigé : graphiques CSS (barres de progression), filtre de période `from`/`to`, export CSV et bouton d'impression PDF sur `/reports`. | — |
| 15 | Départements (UI) | ✅ | Corrigé : recherche, tri (nom / effectif croissant / décroissant), pagination, export CSV, effectif calculé sur les employés actifs et page `/DepartmentDetails/{Id}`. | — |
| 16 | Internationalisation | ✅ | Corrigé : menu, login, accueil, employés, départements, formulaires, détails, rapports, utilisateurs, corbeille et messages sont traduits EN/FR ; `<html lang>` et la culture sont appliqués au démarrage. | — |
| 17 | Inscription (UI) | ✅ | Corrigé : page `/register` (validation, confirmation du mot de passe, e-mail obligatoire) + lien depuis `/login` ; vérification d'adresse par lien à usage unique (`/verify-email`). Sans SMTP configuré, le message est écrit dans `logs/outbox` pour rester testable hors ligne. | — |
| 18 | Gestion des utilisateurs | ✅ | Corrigé : `/UserList` (admin) et `UsersController` — liste, création, changement de rôle, réinitialisation, suppression, avec garde-fous (pas d'auto-suppression, pas d'auto-rétrogradation, au moins un admin). | — |
| 19 | Gestion du mot de passe | ✅ | Corrigé : changement authentifié (`POST /api/auth/change-password`), réinitialisation par un admin (`POST /api/users/{id}/reset-password`) et réinitialisation en libre-service par lien e-mail (`/forgot-password` → `/reset-password`) ; les jetons de reset sont à usage unique, hachés en base et expirent après 30 minutes. | — |
| 20 | Recherche et tri | ✅ | Corrigé : tri serveur (`sortBy` / `sortDirection` : nom, email, date de naissance, département) avec tie-breaker stable, pagination cohérente et debounce de 400 ms sur la recherche. | — |
| 21 | Photos | ✅ | Corrigé : redimensionnement automatique (512 px max), vignette 128 px (`<id>_thumb.png`), nettoyage manuel des fichiers orphelins (`POST /api/employees/photos/cleanup-orphans`) ; les photos SVG de démonstration disposent de vignettes PNG versionnées (`wwwroot/images/thumbnails/*_thumb.png`). | — |
| 22 | Suppression | ✅ | Corrigé : suppression logique (`IsDeleted`/`DeletedAt`), corbeille `/EmployeeTrash`, restauration, suppression définitive, vidage de la corbeille ; index unique email filtré (`IsDeleted = 0`). | — |
| 23 | Concurrence | ✅ | Corrigé : jeton optimiste `Version` (concurrency token EF) sur `Employee` et `Department`, incrémenté à chaque écriture ; version périmée → `409 Conflict` et message dédié côté UI. | — |

### 3.3 Tests et qualité

| # | Élément | État | Détail / impact | Priorité |
|---|---------|-------|-----------------|----------|
| 24 | Couverture API | ✅ | Corrigé : 12 tests ajoutés (CRUD départements, rapports, audit, export CSV, `email-exists`, inscription durcie, PBKDF2), puis 12 tests de gestion des utilisateurs, 9 tests corbeille/concurrence, 3 tests photo, 3 tests UI corbeille, **31 tests plateforme** (exports XLSX/PDF/CSV, versioning, health checks, métriques, audit paginé), 2 tests d'URL d'export côté client et **9 tests de sécurité** (vérification e-mail, reset par lien, vignettes de seed, audit/rétention, rotation/révocation JWT), **47 tests UI bUnit**, **13 tests de hardening plateforme** (ProblemDetails, migrations, PRAGMA SQLite) et **45 tests SMTP/configuration** (alias `MAIL_*`, dialogue SMTP réel, chargement du `.env`). Total : **222/222**. | — |
| 25 | Couverture UI | ✅ | Corrigé : **47 tests bUnit** couvrant les 9 pages précédemment couvertes seulement par Playwright — `Login`, `Register`, `ChangePassword`, `UserList`, `DepartmentList`, `DepartmentDetails`, `EditDepartment`, `Reports`, `Audit` — avec des doubles de test partagés (`TestDoubles.cs`) pour l'authentification, les utilisateurs, les rapports, l'audit et la localisation. | — |
| 26 | Tests de bout en bout | ✅ | Corrigé : suite **Playwright** (`tests/e2e`) — authentification, annuaire, départements, rapports, audit, téléchargements CSV/XLSX/PDF ; API et client Blazor démarrés automatiquement par `playwright.config.ts`. | — |
| 27 | Accessibilité automatisée | ✅ | Corrigé : audit **axe-core** sur toutes les pages publiques et protégées (`wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, `wcag22aa`) + test de navigation clavier. | — |
| 28 | Couverture de code | ✅ | Corrigé : **seuil de 55 % de lignes appliqué et vérifié** par `coverlet.msbuild` 6.0.0 (le collecteur VSTest ne peut pas faire échouer le build) ; le job CI échoue si la couverture totale passe sous le seuil ; rapport `cobertura` + `opencover` publié en artefact et résumé affiché dans le résumé du job. Couverture mesurée : **67,16 % lignes / 60,33 % branches**. | — |
| 29 | Accessibilité (UI) | ✅ | Corrigé : composant `ConfirmDialog` avec piège de focus, fermeture par `Escape` et restauration du focus ; toggler avec `aria-expanded`/`aria-controls` ; `lang` dynamique. | — |
| 30 | Vérification navigateur réelle | ✅ | Corrigé : Chrome DevTools MCP n'étant pas disponible, la vérification est exécutée dans un **Chromium réel** via Playwright et le **Chrome DevTools Protocol** (session CDP). La spec `browser-health.spec.ts` charge 11 pages représentatives, vérifie l'absence d'erreur console, d'exception JavaScript, de requête réseau échouée, de réponse 5xx, collecte les métriques runtime et attache une capture pleine page par écran au rapport Playwright. | — |
| 31 | Documentation | ✅ | Corrigé : `LOOP_02` et `LOOP_03` mis à jour ; le README reflète 222 tests .NET, les 31 tests E2E, le seuil de couverture et l'état réel de l'API. | — |

### 3.3bis Anciens points hors périmètre — désormais implémentés

Ces cinq sujets étaient initialement exclus du lot P2. Ils sont maintenant développés et couverts par des tests de régression (`tests/EmployeeManagement.Tests/SecurityFeaturesTests.cs`) :

| Sujet | État | Implémentation |
|-------|-------|----------------|
| Vérification d'adresse e-mail à l'inscription | ✅ | Un compte créé avec une adresse e-mail doit confirmer celle-ci avant de pouvoir se connecter (`EmailConfirmed`, jeton à usage unique haché, lien `/verify-email`). Les comptes sans e-mail (créés par un administrateur ou historiques) restent actifs immédiatement. |
| Réinitialisation de mot de passe par lien e-mail | ✅ | `/forgot-password` génère un lien à usage unique valable 30 minutes ; `/reset-password` change le mot de passe et révoque toutes les sessions. La réinitialisation administrateur reste disponible. |
| Vignettes pour les photos SVG de démonstration | ✅ | Vignettes PNG de 128 px versionnées dans `EmployeeManagement.Web/wwwroot/images/thumbnails/`, référencées par `PhotoThumbnailPath` (seed + rétro-remplissage des bases existantes). |
| Audit des connexions et rétention des journaux | ✅ | Les événements d'authentification (connexion réussie/échouée, déconnexion, reset, réutilisation de jeton) sont journalisés ; rétention configurable (`Audit:RetentionDays`), purge manuelle et purge quotidienne par `MaintenanceHostedService`. |
| Rotation / révocation des jetons JWT | ✅ | JWT d'accès de 15 minutes, refresh token rotatif de 7 jours, détection de réutilisation (révocation de la famille), blacklist `jti`, `TokensValidAfter` et endpoints `refresh` / `logout` / `logout-all`. |

> **E-mail et SMTP** : l'API résout les alias `MAIL_*`, puis `Email:*`, puis la section historique `Email:Smtp:*`. Un `dotnet run` charge automatiquement le fichier `.env` local (non versionné) ; les variables d'environnement réelles et les arguments de ligne de commande restent prioritaires. Sans `MAIL_HOST` / `Email:Host`, les messages sont écrits dans `Email:OutboxDirectory` (`logs/outbox` par défaut). Mise en place : `cp .env.example .env`, puis renseigner `MAIL_HOST`, `MAIL_PORT`, `MAIL_USERNAME`, `MAIL_PASSWORD` (Gmail : mot de passe d'application) et `MAIL_FROM_ADDRESS`.

---

### 3.4 API, données et exploitation

| # | Élément | État | Détail / impact | Priorité |
|---|---------|-------|-----------------|----------|
| 32 | Migrations EF Core | ✅ | Corrigé : migrations versionnées `InitialCreate` et `AddAuthenticationLifecycle` ; `DatabaseBootstrapper` **baseline** automatiquement les bases legacy (créées par `EnsureCreated`, sans historique) puis applique les migrations en attente ; schéma legacy migré **identique** à une base neuve (diff vide), données conservées (4 employés / 5 départements / 1 utilisateur). | — |
| 33 | Gestion des erreurs API | ✅ | Corrigé : `AddProblemDetails()` + **middleware global d'exceptions** + **filtre global de résultat** ; toutes les erreurs sont servies en `application/problem+json` (RFC 7807) avec `traceId` ; `BadRequest(ModelState)` devient un `ValidationProblemDetails` ; les membres historiques (`error`, `message`, `emailNotVerified`) sont conservés dans les extensions pour ne pas casser le client Blazor ; le challenge JWT renvoie lui aussi un `ProblemDetails`. | — |
| 34 | Health checks | ✅ | Corrigé : `SqliteHealthCheck` + `PhotoStorageHealthCheck` ; `/health` (tous les checks), `/health/live` (liveness sans dépendance), `/health/ready` (readiness) au format JSON, utilisés par le health check Docker. | — |
| 35 | Versioning d'API | ✅ | Corrigé : **Asp.Versioning.Mvc 7.1.0** ; routes canoniques `/api/v1/...` + alias rétro-compatible `/api/...` ; version lisible par segment d'URL ou paramètre `api-version` ; Swagger groupé par version. | — |
| 36 | Conteneurisation et CI/CD | ✅ | Corrigé : `Dockerfile` multi-étapes API + client Blazor/nginx, `.dockerignore`, `docker-compose.yml` (volumes, health checks) et workflow GitHub Actions (build/tests/couverture + seuil, Playwright, images, smoke test compose TLS + sauvegarde). Limite : Docker absent de la machine de développement, les images n'ont donc pas pu être construites localement. | — |
| 37 | HTTPS et déploiement | ✅ | Corrigé : Kestrel en TLS (PKCS#12) + `UseHsts()` + `UseHttpsRedirection()` (**`/health` exempté** pour les sondes sans certificat) ; reverse proxy **nginx** (80 → 301 vers 443, TLS 1.2/1.3, en-têtes HSTS et sécurité) ; certificats auto-signés générés au démarrage de la pile (`scripts/generate-certificates.sh`) ; API `https://localhost:8443` et client `https://localhost:7443`. | — |
| 38 | SQLite | ✅ | Corrigé : **mode WAL** (`journal_mode=WAL`, `synchronous=NORMAL`, `busy_timeout=30000`) appliqué par intercepteur de connexion ; **sauvegarde automatisée** par `sqlite3 .backup` + compression gzip + `integrity_check` + **rétention 14 jours** ; script de restauration associé ; service `backup` dans la pile Docker. | — |
| 39 | Observabilité | ✅ | Corrigé : **Serilog** (console + fichier journalisé par jour, 14 fichiers conservés, `UseSerilogRequestLogging`), niveaux pilotés par `appsettings.json`, et **métriques Prometheus** sur `/metrics` (requêtes, erreurs 5xx, durée, par endpoint). | — |

### 3.5 Corrections apportées

| Écart | Correction | Vérification |
|-------|------------|--------------|
| Inscription avec rôle libre (#1) | Rôle `User` forcé pour tout appelant anonyme ; attribution d'un rôle réservée aux admins authentifiés. | `POST /api/auth/register` avec `Role: "Admin"` → `role: "User"` |
| Politique de mot de passe (#2) | `DataAnnotations` + `ValidatePassword` : 8–100 caractères, lettre et chiffre obligatoires. | Mot de passe `abc` → `400 Bad Request` |
| Hachage des mots de passe (#3) | PBKDF2-SHA256, 100 000 itérations, sel aléatoire ; vérification en temps constant et migration des anciens hachages. | `PasswordHash` commence par `PBKDF2$SHA256$` |
| Anti-bruteforce (#4) | Rate limiter ASP.NET Core : 10 requêtes/minute par adresse IP sur `/api/auth`. | Politique `auth` et `UseRateLimiter` |
| Unicité en base (#7) | Index uniques `NOCASE` sur `Employees.Email` et `Users.Username` ; `DbUpdateException` traduite en `409`. | `PRAGMA index_list` + tests de conflit |
| Injection de formules CSV (#8) | `CsvExport.Escape` préfixe d'une apostrophe les valeurs commençant par `=`, `+`, `-`, `@`, tabulation ou retour chariot. | Export avec une valeur `=CMD()` → `\"'=CMD()\"` |
| Internationalisation (#16) | 261 clés EN/FR, chargées en lot ; culture et `<html lang>` appliqués au démarrage. | Vérification de couverture des clés |
| Export Excel (.xlsx) (#11) | Générateurs `ExcelExport` (ClosedXML 0.104.2) pour les employés, les départements et les rapports ; valeurs écrites en *shared strings* (jamais en formule). | `GET /api/employees/export?format=xlsx` → signature ZIP `PK\x03\x04` |
| Export PDF natif (#11b) | Générateurs `PdfExport` (QuestPDF 2024.3.6) : tableaux paginés, pied de page, polices système. | `GET /api/employees/export?format=pdf` → en-tête `%PDF-` |
| Interface d'audit (#13) | Page Blazor `/audit` (admin) : filtres type d'entité / action / utilisateur / période, pagination, export CSV ; endpoints `/api/audit/paged`, `/api/audit/filters`, `/api/audit/export`. | Page `/audit` + `PlatformFeaturesTests` |
| Health checks (#34) | `SqliteHealthCheck` (joignabilité SQLite) et `PhotoStorageHealthCheck` (répertoire des photos inscriptible) ; `/health`, `/health/live`, `/health/ready` au format JSON. | `curl /health/ready` → `200` + `status: Healthy` |
| Versioning d'API (#35) | Asp.Versioning.Mvc 7.1.0 : routes `/api/v1/...` + alias `/api/...` ; version par segment d'URL ou paramètre `api-version` ; Swagger groupé par version. | `/api/employees` → `200`, `/api/v1/employees` → `200`, `/api/v2/employees` → `404` |
| Conteneurisation et CI/CD (#36) | `Dockerfile` multi-étapes API (SDK → runtime) et client Blazor (SDK → nginx), `.dockerignore`, `docker-compose.yml` (volumes + health checks), workflow GitHub Actions (build/tests/couverture, Playwright, images, smoke test compose). | `docker compose config` ; CI GitHub Actions |
| Observabilité (#39) | Serilog 8.0.3 : bootstrap logger, `UseSerilogRequestLogging()`, console + fichier journalisé par jour (14 fichiers), niveaux pilotés par `appsettings.json` ; métriques Prometheus sur `/metrics`. | `/metrics` → `http_requests_total`, `http_endpoint_requests_total` |
| Tests de bout en bout (#26) | Suite Playwright 1.65.2 : authentification, annuaire, départements, rapports, audit, téléchargements CSV/XLSX/PDF ; API et client démarrés automatiquement. | `npx playwright test` |
| Accessibilité automatisée (#27) | Audit axe-core (`@axe-core/playwright`) de chaque page publique et protégée contre `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa`, `wcag22aa` + test clavier. | `tests/e2e/specs/accessibility.spec.ts` |
| Couverture API (#24) | `ApiCoverageTests` (12), `UserManagementTests` (12), `TrashAndConcurrencyTests` (9), `EmployeePhotoTests` (+3), `BlazorComponentsTests` (+3), `PlatformFeaturesTests` (+31), `SecurityFeaturesTests` (9), `BlazorPageTests` (37), `BlazorAdditionalComponentsTests` (10), `PlatformHardeningTests` (13), `MailConfigurationTests` (27), `SmtpDeliveryTests` (7), `DotEnvConfigurationTests` (11). | `dotnet test` → **222/222** |
| Accessibilité UI (#29) | `ConfirmDialog` réutilisable : focus initial, piège de tabulation, `Escape`, restauration du focus ; ARIA sur le menu. | bUnit + `modal-a11y.js` |
| Client Blazor (culture) | `BlazorWebAssemblyLoadAllGlobalizationData` activé : sans cela, Blazor refuse le changement de culture appliqué au démarrage et **l'interface ne se charge pas**. | Suite Playwright (la page `/login` s'affiche) |
| Client Blazor (pipeline HTTP) | `AuthMessageHandler` enregistré en **transient** et `InnerHandler` non initialisé : le factory HTTP refuse de partager un `DelegatingHandler` (`InnerHandler must be null`). | Suite Playwright (annuaire, départements, rapports, audit) |
| Export des rapports (client) | `ReportsService.BuildQueryString(from, to, format)` construit toujours une query string valide : l'URL `api/v1/reports/export&format=pdf` (sans `?`) provoquait un `404` et aucun téléchargement. | `BlazorServicesTests.ReportsService_Export_BuildsAValidQueryString` + téléchargement PDF E2E |
| Contrastes et nom accessible | Règles CSS ciblées (badges clairs en texte sombre, `.text-secondary-strong`, contrôles désactivés lisibles) et `aria-label` recomposé sur « Move to trash ». | Audit axe-core → **0 violation** |
| Nettoyage des photos orphelines | `POST /api/employees/photos/cleanup-orphans` supprimait tout fichier du dossier d'upload, y compris `.gitkeep` et `.DS_Store`. | `EmployeePhotoService.RemoveOrphanedFiles` ne supprime plus que les fichiers image gérés et ignore les fichiers cachés (`CleanupOrphanedPhotos_DoesNotDeleteNonPhotoFiles`) |
| Cycle de vie du jeton (#5) | Refresh tokens rotatifs, détection de réutilisation (révocation de la famille), blacklist `jti`, `TokensValidAfter`, endpoints `/refresh`, `/logout`, `/logout-all` ; rotation proactive et retry unique côté client Blazor. | `SecurityFeaturesTests` + requêtes live (`POST /api/auth/refresh`, `/logout`) |
| CORS (#6) | `AllowAnyOrigin` remplacé par une liste blanche issue de `Cors:AllowedOrigins` (env `Cors__AllowedOrigins`), repli historique `AllowedCorsOrigins`, défaut `http://localhost:5281`. | `CorsConfiguration.ResolveAllowedOrigins` + en-tête CORS sur une origine non listée |
| Identifiants de démonstration (#9) | Les identifiants `admin` / `Admin123!` étaient affichés sur la page de connexion. | Section `DemoCredentials` désactivée par défaut ; admin initial piloté par `Seed:AdminUsername` / `Seed:AdminPassword` ; `BlazorPageTests` vérifie l'absence et la présence conditionnelle du bloc |
| Base versionnée (#10) | `employee_management.db` (hash admin + données) était suivi par git. | `git rm --cached` + `.gitignore` étendu (`*.db`, `*.db-shm`, `*.db-wal`, `*.sqlite`, `*.sqlite3`) |
| Couverture UI (#25) | 9 pages n'étaient couvertes que par Playwright. | 47 tests bUnit (`BlazorPageTests.cs` + `BlazorAdditionalComponentsTests.cs`) + doubles partagés (`TestDoubles.cs`) |
| Seuil de couverture (#28) | Aucun seuil n'était appliqué. | `coverlet.msbuild` 6.0.0 + `CoverageThreshold = 55` (lignes) ; un seuil de 90 % fait échouer le build (`The total line coverage is below the specified 90`) |
| Migrations EF Core (#32) | `EnsureCreated` + `DatabaseSchemaUpgrader` : toute évolution imposait de supprimer la base. | Migrations `InitialCreate` / `AddAuthenticationLifecycle` + `DatabaseBootstrapper` (baseline des bases legacy) ; diff de schéma legacy-migré / base neuve **vide** |
| `ProblemDetails` (#33) | Les erreurs étaient des chaînes ou des objets libres (`{"error": …}`), sans forme commune. | `AddProblemDetails()` + middleware global + filtre global de résultat ; réponses en `application/problem+json` avec `traceId`, membres legacy conservés dans les extensions |
| HTTPS et déploiement (#37) | L'application et les conteneurs n'exposaient que du HTTP. | Kestrel TLS (PKCS#12) + HSTS + redirection 307 (API) / 301 (nginx) ; `/health` exempté ; certificats auto-signés générés par la pile |
| SQLite : WAL et sauvegarde (#38) | Pas de mode WAL ni de sauvegarde automatisée. | PRAGMA `journal_mode=WAL` + `synchronous=NORMAL` + `busy_timeout=30000` ; sauvegarde `sqlite3 .backup` + gzip + `integrity_check` + rétention 14 j ; restauration testée (4 employés restaurés) |
| Documentation (#31) | README, `LOOP_02` et `LOOP_03` alignés sur l'état livré. | Relecture |

### 3.6 Prochaines étapes recommandées

| Ordre | Action | Points couverts | Effort |
|-------|--------|----------------|--------|
| 1 | **Externaliser la clé JWT** dans un secret d'environnement (`Jwt__Key`) et supprimer le fallback de développement | #5 | XS |
| 2 | **Configurer le relais SMTP de production** via `MAIL_*` / `Email:Host` (le `.env` local est pris en charge par `dotnet run` et Docker Compose) et valider l'envoi réel avec le domaine d'expédition de production | #17, #19 | XS |
| 3 | **Remplacer les certificats auto-signés** par un certificat émis par une autorité de confiance (Let's Encrypt, PKI interne) et configurer `Email:PublicWebUrl` en `https` | #37 | M |
| 4 | **Externaliser les sauvegardes** (stockage objet hors machine, réplication, test de restauration régulier) et monitored la rétention | #38 | M |
| 5 | **Remonter le seuil de couverture** vers 70 % puis 80 % au fur et à mesure des nouveaux tests | #28 | S |

> Les 10 points P2 fonctionnels (#12, #14, #15, #17, #18, #19, #20, #21, #22, #23), les 9 points P2 plateforme (#11, #11b, #13, #26, #27, #34, #35, #36, #39), les 10 points P2 robustesse (#5, #6, #9, #10, #25, #28, #32, #33, #37, #38) et la vérification navigateur réelle (#30) sont livrés et vérifiés. Aucun écart P2 ne reste ouvert.

---

## 4. Architecture

```text
EmployeeManagement/
├── global.json                        # Épingle le SDK .NET 7.0.317
├── EmployeeManagement.sln             # Solution .NET
├── docker-compose.yml                 # Pile TLS : certificats + API + client nginx + sauvegarde
├── .dockerignore
├── .gitignore                         # Exclut *.db, *.db-wal, *.db-shm, *.sqlite, artefacts
├── EmployeeManagement.Models/         # Modèles partagés (Employee, Department, User, AuditLog, PagedResult…)
├── EmployeeManagement.Api/            # REST API + EF Core SQLite (employee_management.db)
│   ├── Configuration/                 # CorsConfiguration, SeedSettings (section DemoCredentials)
│   ├── Controllers/                   # Auth, Users, Employees, Departments, Reports, Audit
│   ├── Data/                          # AppDbContext, DbInitializer (seed), DatabaseBootstrapper,
│   │                                  # SqlitePragmaInterceptor, Migrations/ (InitialCreate, AddAuthenticationLifecycle)
│   ├── Health/                        # SqliteHealthCheck, PhotoStorageHealthCheck
│   ├── Middleware/                    # GlobalExceptionMiddleware, ProblemDetailsFactory, ProblemDetailsResultFilter
│   ├── Observability/                 # RequestMetrics (exposition Prometheus)
│   ├── Repositories/                  # Accès données employés / départements
│   ├── Services/                      # AuthService (JWT), TokenService, AuditService, EmployeePhotoService,
│   │                                  # CsvExport, ExcelExport (ClosedXML), PdfExport (QuestPDF)
│   └── Dockerfile
├── EmployeeManagement.Web/            # Client Blazor WebAssembly
│   ├── Pages/                         # Employés, départements, rapports, audit, utilisateurs, corbeille, login, register
│   ├── Services/                      # Services HTTP (employees, departments, reports, users, audit, auth) + localisation
│   ├── Auth/                          # Token handler, état d'authentification
│   ├── nginx.conf                     # Serveur statique du client publié (HTTP → 301 HTTPS, TLS 1.2/1.3)
│   └── Dockerfile
├── scripts/                           # Outillage d'exploitation
│   ├── generate-certificates.sh       # Certificat auto-signé (PEM + PKCS#12 pour Kestrel)
│   ├── backup-sqlite.sh               # Snapshot .backup + gzip + integrity_check + rétention
│   ├── restore-sqlite.sh              # Restauration depuis une archive .db.gz
│   ├── backup-loop.sh                 # Boucle de sauvegarde périodique (service Docker)
│   ├── coverage-summary.py            # Résumé de couverture pour le résumé de job GitHub
│   └── Dockerfile.tools               # Image utilitaire (sqlite3, openssl, gzip)
├── tests/
│   ├── EmployeeManagement.Tests/      # xUnit, SQLite, WebApplicationFactory, bUnit, coverlet.msbuild
│   └── e2e/                           # Playwright : E2E + audit axe-core
└── documentation/                     # Audits, plan, architecture, rapport de tests, auto-pass
```

---

## 5. Stack technique et versions vérifiées

- **OS** : macOS (Apple Silicon `arm64`)
- **.NET SDK** : `7.0.317` (`net7.0`)
- **SQLite** : `/usr/bin/sqlite3` `3.54.0`
- **Node.js** : `26.0.0` / npm `11.12.1` (suite Playwright)
- **Packages principaux** :
  - `Microsoft.EntityFrameworkCore.Sqlite` `7.0.20`, `Microsoft.EntityFrameworkCore.Design` `7.0.20`
  - `Microsoft.AspNetCore.Authentication.JwtBearer` `7.0.20`, `System.IdentityModel.Tokens.Jwt` `7.0.2`
  - `Swashbuckle.AspNetCore` `6.5.0`
  - `Microsoft.AspNetCore.Components.WebAssembly` `7.0.20`
  - `Microsoft.AspNetCore.Mvc.Testing` `7.0.20`, `bunit` `1.40.0`, `xunit` `2.4.2`
  - `coverlet.collector` `3.2.0`, `coverlet.msbuild` `6.0.0` (seuil de couverture enforceable)
  - `SixLabors.ImageSharp` `2.1.9` (redimensionnement, vignettes, décodage des images)
  - `ClosedXML` `0.104.2` (export `.xlsx`), `QuestPDF` `2024.3.6` (export `.pdf`)
  - `Asp.Versioning.Mvc` `7.1.0`, `Asp.Versioning.Mvc.ApiExplorer` `7.1.0` (versioning d'API)
  - `Serilog.AspNetCore` `8.0.3`, `Serilog.Settings.Configuration` `8.0.4` (observabilité)
  - `@playwright/test` `1.65.2`, `@axe-core/playwright` `4.14.1` (E2E + accessibilité)

> **Note IDE macOS** : Visual Studio 2022 (Windows) n'existe pas nativement sur macOS. Le projet est développé et validé via le CLI `.NET` (`dotnet`).

---

## 6. Modèle de données

| Table | Colonnes principales |
|-------|----------------------|
| `Employees` | `EmployeeId`, `FirstName`, `LastName`, `Email` (unique **sur les lignes actives**), `DateOfBirth`, `Gender`, `DepartmentId` (FK), `PhotoPath`, `PhotoThumbnailPath`, `IsDeleted`, `DeletedAt`, `Version` (concurrency token), `CreatedAt`, `UpdatedAt`, `CreatedBy`, `UpdatedBy` |
| `Departments` | `DepartmentId`, `DepartmentName` (unique), `Version` (concurrency token), `CreatedAt`, `UpdatedAt`, `CreatedBy`, `UpdatedBy` |
| `Users` | `Id`, `Username` (unique), `PasswordHash` (PBKDF2-SHA256 salé), `Role` (`Admin`/`User`), `Email`, `EmailConfirmed`, `TokensValidAfter`, `CreatedAt` |
| `UserTokens` | Jetons d'authentification hachés : `Id`, `UserId` (FK), `TokenHash` (unique), `Purpose` (`Refresh`/`EmailVerification`/`PasswordReset`), `FamilyId`, `ExpiresAt`, `CreatedAt`, `RevokedAt`, `ReplacedByTokenHash` |
| `RevokedAccessTokens` | Blacklist des JWT : `Id`, `UserId` (FK), `Jti` (unique), `ExpiresAt`, `RevokedAt` |
| `AuditLogs` | `Id`, `EntityType`, `EmployeeId`/`DepartmentId`, `Action` (`Created`/`Updated`/`Deleted`/`Restored`/`Purged`…), `Details`, `CreatedAt`, `CreatedBy` |

Index spécifiques :

- `IX_Employees_Email` — index unique **filtré** `WHERE "IsDeleted" = 0` : l'e-mail d'un employé mis à la corbeille peut être réutilisé, la restauration d'un doublon renvoie `409`.
- `Version` est déclaré `IsConcurrencyToken` sur `Employee` et `Department` ; `AppDbContext.ApplyVersionIncrement()` l'incrémente à chaque `SaveChanges` (EF Core `rowversion` natif indisponible sur SQLite).

- Au démarrage, `DbInitializer.InitializeAsync()` applique les **migrations EF Core** (`DatabaseBootstrapper.MigrateAsync`), garantit les 5 départements (`IT`, `HR`, `Finance`, `Marketing`, `Sales`), insère 4 employés de démonstration et crée le compte administrateur initial **sur une base vide seulement** (identifiants pilotés par `Seed:AdminUsername` / `Seed:AdminPassword`).
- Une base existante n'est jamais supprimée ni écrasée.
- ✅ **Migrations EF Core** : deux migrations versionnées sont livrées —
  - `20261203201412_InitialCreate` : schéma d'origine (employés, départements, utilisateurs, audit) ;
  - `20261203201430_AddAuthenticationLifecycle` : tables `UserTokens` et `RevokedAccessTokens`, colonnes `Email` / `EmailConfirmed` / `TokensValidAfter` / `CreatedAt` sur `Users`.
- **Baseline automatique** : une base créée par l'ancien `EnsureCreated` (donc **sans** table `__EFMigrationsHistory`) est détectée au démarrage ; l'identifiant de la migration correspondante est inséré dans l'historique, puis les migrations en attente sont appliquées. Le schéma obtenu est **identique** à celui d'une base neuve (diff vide) et les données sont conservées.
- Le **mode WAL** est activé juste après la migration (SQLite refuse de changer le mode de journal d'une base jamais écrite) : `journal_mode=WAL`, `synchronous=NORMAL`, `busy_timeout=30000` (intercepteur `SqlitePragmaInterceptor`).
- Pour reprendre une base existante après une évolution : ne **plus** supprimer le fichier `.db` ; les migrations s'appliquent au démarrage.

---

## 7. API REST

Base : `http://localhost:5280` — documentation interactive : `http://localhost:5280/swagger` (bouton **Authorize** avec `Bearer <token>`).

### Versioning

Les routes sont **versionnées** : la forme canonique est `/api/v{version}/{controller}` (par exemple `/api/v1/employees`). Les routes historiques `/api/{controller}` sont conservées comme **alias rétro-compatible** et répondent à la version `1.0` par défaut. Une version inconnue (`/api/v2/...`) renvoie `404`. La version peut aussi être passée via le paramètre de requête `api-version`.

> Dans les tableaux ci-dessous, le préfixe `/api/...` désigne indifféremment `/api/...` ou `/api/v1/...`.

### Authentification

| Méthode | Route | Accès | Description |
|---------|-------|-------|-------------|
| `POST` | `/api/auth/register` | Anonyme | Crée un utilisateur (`username`, `email`, `password`). Un appelant anonyme obtient toujours le rôle `User` ; avec une adresse e-mail, le compte doit être vérifié avant la connexion. Un administrateur authentifié peut choisir le rôle et crée un compte confirmé immédiatement. |
| `POST` | `/api/auth/login` | Anonyme | Retourne `{ token, refreshToken, accessTokenExpiresAt, refreshTokenExpiresAt, role, username, message }`. Un compte non vérifié renvoie `401` avec `emailNotVerified: true`. |
| `POST` | `/api/auth/refresh` | Anonyme | Échange un refresh token contre une nouvelle paire ; la réutilisation d'un token déjà tourné révoque toute la famille. |
| `POST` | `/api/auth/logout` | Anonyme (token optionnel) | Blackliste le JWT courant et révoque le refresh token fourni. |
| `POST` | `/api/auth/logout-all` | Authentifié | Révoque tous les refresh tokens et invalide tous les JWT déjà émis pour le compte. |
| `POST` | `/api/auth/change-password` | Authentifié | Change le mot de passe du compte courant (`currentPassword`, `newPassword`) et retourne une nouvelle paire de jetons ; les autres sessions sont révoquées. |
| `POST` | `/api/auth/verify-email` | Anonyme | Active le compte à partir du jeton à usage unique reçu par e-mail (`token`). |
| `POST` | `/api/auth/resend-verification` | Anonyme | Renvoie un lien de vérification (`email`) ; réponse générique anti-énumération. |
| `POST` | `/api/auth/forgot-password` | Anonyme | Envoie un lien de réinitialisation (`email`) ; réponse générique anti-énumération. |
| `POST` | `/api/auth/reset-password` | Anonyme | Change le mot de passe avec le jeton reçu par e-mail (`token`, `newPassword`) et révoque toutes les sessions. |

### Utilisateurs (admin)

| Méthode | Route | Accès | Description |
|---------|-------|-------|-------------|
| `GET` | `/api/users` | **Admin** | Liste des comptes (`UserSummary`). |
| `GET` | `/api/users/{id}` | **Admin** | Détail d'un compte. |
| `POST` | `/api/users` | **Admin** | Crée un compte (`username`, `email?`, `password`, `role`) — confirmé immédiatement. |
| `PUT` | `/api/users/{id}/role` | **Admin** | Change le rôle (`role`). |
| `POST` | `/api/users/{id}/reset-password` | **Admin** | Réinitialise le mot de passe (`newPassword`). |
| `DELETE` | `/api/users/{id}` | **Admin** | Supprime un compte (auto-suppression et suppression du dernier admin refusées). |

### Employés

| Méthode | Route | Accès | Description |
|---------|-------|-------|-------------|
| `GET` | `/api/employees` | User/Admin | Liste paginée et triée : `searchTerm`, `departmentId`, `pageNumber` (1), `pageSize` (10), `sortBy` (`id`/`name`/`email`/`dateOfBirth`/`department`), `sortDirection` (`asc`/`desc`) → `PagedResult<Employee>`. |
| `GET` | `/api/employees/{id}` | User/Admin | Détail d'un employé avec son département. |
| `GET` | `/api/employees/email-exists` | User/Admin | `email`, `excludingEmployeeId` → vérification d'unicité (sur les employés actifs). |
| `GET` | `/api/employees/export` | **Admin** | Export filtré **et trié** (`searchTerm`, `departmentId`, `sortBy`, `sortDirection`) au format `?format=csv` (défaut), `xlsx` ou `pdf`. |
| `POST` | `/api/employees` | **Admin** | Création. |
| `PUT` | `/api/employees/{id}` | **Admin** | Mise à jour ; `version` périmée → `409 Conflict`. |
| `DELETE` | `/api/employees/{id}` | **Admin** | **Suppression logique** : l'employé part en corbeille (photos conservées). |
| `GET` | `/api/employees/trash` | **Admin** | Liste des employés en corbeille. |
| `POST` | `/api/employees/{id}/restore` | **Admin** | Restaure un employé (e-mail déjà utilisé → `409`). |
| `DELETE` | `/api/employees/{id}/purge` | **Admin** | Suppression définitive (et suppression des fichiers photo). |
| `POST` | `/api/employees/trash/empty` | **Admin** | Vide la corbeille. |
| `POST` | `/api/employees/photos/cleanup-orphans` | **Admin** | Supprime les fichiers photo non référencés. |
| `POST` | `/api/employees/{id}/photo` | **Admin** | Upload multipart (`file`), JPG/PNG/WebP, 2 Mo max, redimensionné + vignette. |
| `DELETE` | `/api/employees/{id}/photo` | **Admin** | Suppression de la photo (retour à l'avatar par défaut). |

### Départements

| Méthode | Route | Accès | Description |
|---------|-------|-------|-------------|
| `GET` | `/api/departments` | User/Admin | Liste des départements avec `EmployeeCount` (employés actifs). |
| `GET` | `/api/departments/{id}` | User/Admin | Détail d'un département. |
| `GET` | `/api/departments/export` | **Admin** | Export des départements (id, nom, effectif, date de création) au format `?format=csv` (défaut), `xlsx` ou `pdf`. |
| `POST` | `/api/departments` | **Admin** | Création. |
| `PUT` | `/api/departments/{id}` | **Admin** | Mise à jour ; `version` périmée → `409 Conflict`. |
| `DELETE` | `/api/departments/{id}` | **Admin** | Suppression, refusée si des employés **actifs** y sont rattachés. |

### Rapports et audit

| Méthode | Route | Accès | Description |
|---------|-------|-------|-------------|
| `GET` | `/api/reports/dashboard` | User/Admin | `TotalEmployees`, `TotalDepartments`, répartitions par département et par genre. Filtre `from`/`to` sur `CreatedAt`. |
| `GET` | `/api/reports/departments` | User/Admin | Effectif par département (filtre `from`/`to`). |
| `GET` | `/api/reports/genders` | User/Admin | Effectif par genre (filtre `from`/`to`). |
| `GET` | `/api/reports/export` | **Admin** | Export du rapport (synthèse, départements, genres) au format `?format=csv` (défaut), `xlsx` ou `pdf`, avec filtre `from`/`to`. |
| `GET` | `/api/audit` | **Admin** | Journal filtrable (`entityType`, `entityId`, `limit` = 100). |
| `GET` | `/api/audit/paged` | **Admin** | Journal paginé et filtré : `entityType`, `entityId`, `action`, `createdBy`, `from`, `to`, `pageNumber` (1), `pageSize` (20, max 200) → `PagedResult<AuditLog>`. |
| `GET` | `/api/audit/filters` | **Admin** | Valeurs distinctes disponibles pour le filtrage (`actions`, `entityTypes`). |
| `GET` | `/api/audit/export` | **Admin** | Export CSV du journal (mêmes filtres que `/paged`). |
| `GET` | `/api/audit/employee/{id}` | **Admin** | Historique d'un employé. |
| `GET` | `/api/audit/department/{id}` | **Admin** | Historique d'un département. |

### Exploitation

| Méthode | Route | Accès | Description |
|---------|-------|-------|-------------|
| `GET` | `/health` | Anonyme | État de tous les checks (base SQLite, stockage des photos) au format JSON. |
| `GET` | `/health/live` | Anonyme | *Liveness* : répond `200` sans toucher aux dépendances. |
| `GET` | `/health/ready` | Anonyme | *Readiness* : `200` uniquement si la base et le stockage des photos sont disponibles. |
| `GET` | `/metrics` | Anonyme | Métriques HTTP au format Prometheus : `http_requests_total`, `http_request_errors_total`, `http_request_duration_milliseconds_total`, `http_endpoint_requests_total`, `http_endpoint_errors_total`, `http_endpoint_duration_milliseconds_total`. |

- CORS : politique `AllowBlazorClient` — **liste blanche d'origines** issue de `Cors:AllowedOrigins` (variable d'environnement `Cors__AllowedOrigins`), avec repli sur la clé historique `AllowedCorsOrigins` et valeur par défaut `http://localhost:5281`. La politique **ne retombe jamais sur `AllowAnyOrigin`** ; les méthodes et en-têtes autorisés sont explicites.
- Erreurs : **RFC 7807 `ProblemDetails`** sur toutes les réponses d'erreur (`application/problem+json`) : `400` (validation → `ValidationProblemDetails`), `401`, `403`, `404`, `409` (unicité / concurrence), `500` (erreur serveur journalisée, message interne **jamais divulgué**). Chaque payload contient un `traceId`. Les membres historiques (`error`, `message`, `emailNotVerified`) sont conservés dans les **extensions** afin de ne pas casser le client Blazor existant.
- HTTPS : hors environnement `Development` et `Testing`, l'API active **HSTS** puis **redirige** les requêtes HTTP en `307` vers HTTPS ; les sondes `/health*` sont **exemptées** (l'orchestrateur n'a pas le certificat).
- Observabilité : chaque requête est journalisée par Serilog (`UseSerilogRequestLogging`) dans la console et dans `EmployeeManagement.Api/logs/employee-management-*.log` (fichiers journaliers, 14 conservés).

---

## 8. Authentification et rôles

- **JWT HS256**, `Issuer = EmployeeManagementApi`, `Audience = EmployeeManagementClient`. Le jeton d'accès expire après **15 minutes** (`Jwt:AccessTokenMinutes`) ; le refresh token après **7 jours** (`Jwt:RefreshTokenDays`). Les refresh tokens sont hachés en base, tournés à chaque usage et rattachés à une famille : toute réutilisation révoque la famille entière.
- **Révocation** : blacklist des `jti` d'accès (`RevokedAccessTokens`) et horodatage `User.TokensValidAfter` ; `logout` révoque la session courante, `logout-all` toutes les sessions, et un changement/reset de mot de passe révoque tout.
- Politiques d'autorisation :
  - `UserOrAdmin` : lecture des employés, départements et rapports.
  - `AdminOnly` : toutes les écritures, l'export CSV et l'audit.
- **Compte par défaut** : le compte administrateur initial est créé **uniquement sur une base vide**, avec les identifiants de la section `Seed` (`admin` / `Admin123!` par défaut, surchargeable via `Seed__AdminUsername` / `Seed__AdminPassword`). La section `DemoCredentials` est **désactivée par défaut** : aucun compte de démonstration n'est créé et `/login` n'affiche aucun identifiant (à activer explicitement avec `DemoCredentials__Enabled=true` + `DemoCredentials__Username` / `DemoCredentials__Password`).
- **Inscription** : `POST /api/auth/register` est anonyme ; le rôle demandé est ignoré pour un appelant anonyme (toujours `User`). Seul un administrateur authentifié peut créer un compte `Admin`. Une inscription anonyme avec adresse e-mail doit confirmer celle-ci (`/verify-email`) avant de se connecter ; sans adresse e-mail, le compte reste actif immédiatement pour préserver le comportement historique et les tests existants. Les comptes créés par un administrateur sont confirmés d'office.
- **E-mail** : la configuration est résolue dans l'ordre `MAIL_*` > `Email:*` > `Email:Smtp:*`. Un `dotnet run` charge automatiquement le fichier `.env` local (hors environnement `Testing`) ; les variables d'environnement réelles et les arguments de ligne de commande restent prioritaires. Si `MAIL_HOST` / `Email:Host` est renseigné, les messages partent par SMTP (STARTTLS sur le port 587, TLS implicite sur 465 ou `smtps`) ; sinon ils sont écrits dans `Email:OutboxDirectory` (`logs/outbox`). Les liens pointent vers `Email:PublicWebUrl` (`http://localhost:5281` par défaut).
- **Mots de passe** : 8–100 caractères, au moins une lettre et un chiffre ; hachage **PBKDF2-SHA256** (100 000 itérations, sel de 16 octets). Les hachages HMAC hérités sont acceptés une dernière fois puis migrés automatiquement.
- **Anti-bruteforce** : rate limiting de 10 requêtes/minute par IP sur `/api/auth` (désactivé dans l'environnement de test).
- Côté Blazor : le jeton d'accès et le refresh token sont stockés dans `localStorage` ; `AuthMessageHandler` ajoute le Bearer, renouvelle la paire à l'expiration et tente une seule fois après un `401`, sinon il déconnecte.
- **Audit** : les connexions réussies/échouées, déconnexions, changements/resets de mot de passe et réutilisations de jeton sont journalisés dans `AuditLogs` (type `Auth`).

---

## 9. Interface Blazor WebAssembly

| Route | Page | Accès |
|-------|------|-------|
| `/` | Accueil | Public |
| `/login` | Connexion | Public |
| `/register` | Création de compte | Public |
| `/verify-email?token=…` | Vérification de l'adresse e-mail | Public |
| `/forgot-password` | Demande de réinitialisation par e-mail | Public |
| `/reset-password?token=…` | Choix d'un nouveau mot de passe | Public |
| `/EmployeeList` | Liste des employés (cartes, recherche avec debounce, tri, pagination, exports CSV/Excel/PDF, vignettes) | Authentifié |
| `/EmployeeDetails` et `/EmployeeDetails/{Id}` | Détail d'un employé | Authentifié |
| `/editemployee` et `/editemployee/{Id}` | Création / édition (photo, validation, unicité email, gestion du conflit de concurrence) | Authentifié |
| `/DepartmentList` | Liste des départements (recherche, tri, pagination, effectif, exports CSV/Excel/PDF) | Authentifié |
| `/DepartmentDetails/{Id}` | Détail d'un département et de ses membres | Authentifié |
| `/editdepartment` et `/editdepartment/{Id}` | Création / édition d'un département | Authentifié |
| `/reports` | Tableau de bord et rapports (graphiques, période, exports CSV/Excel/PDF, impression PDF) | Authentifié |
| `/audit` | Journal d'audit (filtres type d'entité / action / utilisateur / période, pagination, export CSV) | **Admin** |
| `/UserList` | Gestion des utilisateurs (rôles, réinitialisation, suppression) | **Admin** |
| `/ChangePassword` | Changement de mot de passe | Authentifié |
| `/EmployeeTrash` | Corbeille (restauration, suppression définitive, vidage) | **Admin** |

Comportements notables : états *chargement / vide / erreur*, modale de confirmation (suppression → corbeille, suppression définitive), aperçu et remplacement de photo, vignettes dans les listes, prévention de double soumission, sélecteur de langue EN/FR, message dédié quand une modification concurrente est détectée (`409`).

---

## 10. Gestion des photos

- Formats autorisés : **JPG/JPEG, PNG, WebP** ; taille maximale **2 Mo**.
- Vérification de l'extension **et** des octets d'en-tête (magic numbers) pour rejeter les fichiers déguisés.
- Décodage réel de l'image (ImageSharp 2.1.9) : un contenu corrompu est refusé même si l'en-tête est valide.
- **Redimensionnement automatique** : l'image stockée est ramenée à **512 px maximum** (redimensionnement écrit via un fichier temporaire puis remplacement atomique).
- **Vignette** : une vignette **128 px** (`<id>_thumb.png`) est générée à chaque upload et utilisée dans les listes (annuaire, corbeille, détail département).
- Stockage dans `wwwroot/uploads/employees/` avec des noms uniques ; les fichiers ne sont jamais écrasés.
- Remplacement : l'ancienne image **et** son vignette sont supprimées **uniquement** si aucun autre employé ne les référence.
- Suppression de la photo : retour à l'avatar par défaut, vignette réinitialisée, fichiers supprimés.
- Suppression **logique** de l'employé : les fichiers sont **conservés** (restauration possible) ; la **suppression définitive** les supprime.
- `POST /api/employees/photos/cleanup-orphans` supprime les fichiers non référencés par un employer (nettoyage manuel).

---

## 11. Exports, rapports, audit, corbeille et concurrence

### Formats d'export

Le paramètre `format` de la query string sélectionne le format ; **le CSV reste le format par défaut** (rétro-compatible).

| Format | Technologie | Contenu |
|--------|-------------|---------|
| `csv` | `CsvExport` (maison) | Une ligne d'en-tête + une ligne par enregistrement. |
| `xlsx` | **ClosedXML 0.104.2** | Classeur Excel : une feuille par section, en-têtes figés, largeurs ajustées. |
| `pdf` | **QuestPDF 2024.3.6** | Document paginé : titre, tableau, pied de page, polices système. |

- **Sécurité des formules** : le CSV neutralise les préfixes de formule (`=`, `+`, `-`, `@`, tabulation, retour chariot) en les préfixant d'une apostrophe ; le `.xlsx` écrit **toutes** les valeurs en *shared strings* (jamais en formule) ⇒ pas d'injection de formule possible dans Excel.
- **Employés** : colonnes `EmployeeId, FirstName, LastName, Email, DateOfBirth, Gender, DepartmentId, DepartmentName, PhotoPath`, nom de fichier `employees_export_yyyyMMdd_HHmmss.<ext>`.
- **Départements** : `DepartmentId, DepartmentName, EmployeeCount, CreatedAt`.
- **Rapports** : sections `Summary`, `Department`, `Gender`.
- **Format non supporté** → `400 Bad Request` avec la liste des formats acceptés.
- Boutons **Export CSV / Export Excel / Export PDF** sur `/EmployeeList`, `/DepartmentList` et `/reports` ; l'export d'audit est disponible au format CSV sur `/audit`.
- **PDF** : le générateur natif QuestPDF est utilisé ; le bouton **Impression / PDF** de `/reports` reste disponible en complément (impression navigateur).

### Autres règles métier

- **Rapports** : agrégations calculées côté API (aucun calcul métier dans le client), graphiques CSS sans dépendance externe.
- **Corbeille** : `DELETE /api/employees/{id}` bascule `IsDeleted = true` et renseigne `DeletedAt` ; la restauration remet les deux à zéro ; la suppression définitive supprime la ligne.
- **Concurrence** : `Version` est un concurrency token ; une écriture fondée sur une version périmée est rejetée par `409 Conflict` (`EmployeeConcurrencyException` / `DepartmentConcurrencyException`).
- **Audit** : chaque création, mise à jour, suppression, restauration ou purge écrit une entrée `AuditLogs` avec l'utilisateur courant (`IHttpContextAccessor`) et un résumé des changements ; l'interface `/audit` permet de filtrer et paginer ces entrées.

---

## 12. Internationalisation

- Deux cultures : **anglais** (`en`, par défaut) et **français** (`fr`), avec **261 clés** (parité EN/FR vérifiée, aucun doublon) couvrant navigation, connexion, inscription, accueil, employés, départements, formulaires, détails, rapports, audit, utilisateurs, corbeille et messages d'erreur.
- Traductions dans `LocalizationService` (dictionnaire clé → valeur, repli sur l'anglais) ; chargement en lot via `GetStrings` pour limiter les appels JS.
- Culture persistée dans `localStorage` sous la clé `ui_culture` ; appliquée au démarrage (`CultureInfo` + `document.documentElement.lang`) et le sélecteur du menu recharge l'application pour changer de langue.
- Les messages dynamiques utilisent des gabarits (`"Department {0} was deleted."`) formatés dans la culture courante.

---

## 13. Accessibilité

- Lien d'évitement **« Skip to main content »** visible au focus, localisé.
- Landmarks `<main>` et `<nav aria-label>` ; menu hamburger avec `aria-expanded`, `aria-controls` et libellé traduit.
- Modale de suppression extraite dans `ConfirmDialog` : `role="dialog"`, `aria-modal`, titre et description liés, **piège de focus**, fermeture par **`Escape`** et **restauration du focus** sur le bouton d'origine (`modal-a11y.js`).
- `aria-label` explicites sur les actions répétées (View/Edit/Delete par employé), `aria-live` sur les états de chargement.
- `<html lang>` synchronisé avec la langue choisie.
- Styles `:focus-visible` et contraste renforcé sur les badges et boutons.
- **Audit automatisé** : la suite Playwright exécute un audit **axe-core** sur chaque page publique et protégée, contre les règles `wcag2a`, `wcag2aa`, `wcag21a`, `wcag21aa` et `wcag22aa` ; un test de navigation clavier complète la vérification. Le résultat attendu est **zéro violation**.
- `BlazorWebAssemblyLoadAllGlobalizationData` est activé : sans lui, Blazor refuse le changement de culture appliqué au démarrage et **l'interface ne se charge pas**.

---

## 14. Tests automatisés

### 14.1 Tests .NET (xUnit)

```bash
dotnet test tests/EmployeeManagement.Tests/EmployeeManagement.Tests.csproj
```

**222 tests, 0 échec** — répartition :

| Fichier | Nb | Couverture |
|---------|----|-----------|
| `ModelValidationTests` | 5 | Règles de validation des modèles, genre, dates |
| `ApiIntegrationTests` | 13 | Endpoints, CORS, authentification, cycle CRUD complet |
| `ApiCoverageTests` | 12 | CRUD départements, rapports, audit, export CSV, `email-exists`, inscription durcie, PBKDF2, rôles |
| `UserManagementTests` | 12 | Inscription, gestion des utilisateurs (rôles, reset, suppression), changement de mot de passe, garde-fous admin |
| `TrashAndConcurrencyTests` | 9 | Suppression logique, corbeille, restauration, purge, réutilisation d'e-mail, contrôle d'accès admin, `Version` et `409 Conflict` |
| `BlazorServicesTests` | 7 | Sérialisation, erreurs/timeouts, upload et suppression de photo, URL d'export (CSV/XLSX/PDF) |
| `SqlitePersistenceTests` | 2 | Seed idempotent, persistance réelle sur fichier SQLite |
| `BlazorComponentsTests` | 8 | Rendu bUnit de la liste, détails, formulaires, validation, modale, corbeille (restauration / purge / vidage) |
| `BlazorPageTests` | 37 | Rendu bUnit de `Login`, `Register`, `ChangePassword`, `UserList`, `DepartmentList`, `DepartmentDetails`, `EditDepartment`, `Reports` et `Audit` (doubles de test partagés) |
| `BlazorAdditionalComponentsTests` | 10 | Rendu bUnit complémentaire des mêmes pages (`Login` avec/sans identifiants de démonstration, `Register`, `ChangePassword`, `UserList`, `DepartmentList`, `DepartmentDetails`, `EditDepartment`, `Reports`, `Audit`) |
| `EmployeePhotoTests` | 9 | Formats acceptés/refusés, taille, redimensionnement 512 px, vignette 128 px, conservation des fichiers en corbeille, nettoyage des orphelins, préservation des fichiers non-image |
| `PlatformFeaturesTests` | 31 | Exports XLSX (signature `PK`), PDF (en-tête `%PDF-`), CSV par défaut, format invalide → `400`, routes `/api/v1/...` et legacy, version inconnue → `404`, health checks, métriques Prometheus, audit paginé / filtres / export / plage de dates inversée / contrôle admin |
| `SecurityFeaturesTests` | 9 | Vérification e-mail à l'inscription, inscription sans e-mail toujours active, reset par lien e-mail à usage unique, réponse générique anti-énumération, vignettes des SVG de seed, audit des connexions + rétention/purge, rotation et détection de réutilisation des refresh tokens, blacklist au logout, changement de mot de passe |
| `PlatformHardeningTests` | 13 | `ProblemDetails` (middleware, filtre, validation), migrations EF Core (base neuve, **baseline** d'une base legacy, idempotence), PRAGMA SQLite (WAL, `busy_timeout`, `synchronous`) + 2 tests d'intégration HTTP `ProblemDetails` |
| `MailConfigurationTests` | 27 | Résolution des alias `MAIL_*`, `Email:*` et `Email:Smtp:*`, schéma TLS (STARTTLS/SSL implicite), timeout, option de révocation, repli outbox |
| `SmtpDeliveryTests` | 7 | Dialogue SMTP réel contre un faux relais loopback : livraison, authentification, relais injoignable/timeout, e-mails de vérification et de réinitialisation |
| `DotEnvConfigurationTests` | 11 | Chargement du `.env`, parsing (guillemets, commentaires, BOM), précédence environnement/CLI, recherche du fichier |

Les tests d'intégration utilisent `WebApplicationFactory` avec une base SQLite temporaire et se connectent via `/api/auth/login` avant chaque appel protégé.

### 14.2 Seuil de couverture (#28)

```bash
dotnet test tests/EmployeeManagement.Tests/EmployeeManagement.Tests.csproj \
  /p:CollectCoverage=true /p:CoverletOutput=./TestResults/coverage
```

- Le seuil vit dans `EmployeeManagement.Tests.csproj` : **`CoverageThreshold = 55`** (lignes, `ThresholdStat = total`). Il est appliqué par **`coverlet.msbuild` 6.0.0**, car le collecteur VSTest (`XPlat Code Coverage`) ne peut pas faire échouer le build.
- La valeur est forcée sans condition : une propriété MSBuild globale passée en ligne de commande (`/p:CoverageThreshold=70`) l'emporte toujours.
- Le job CI échoue si la couverture totale passe sous le seuil : `The total line coverage is below the specified 55`.
- Sorties : `cobertura` + `opencover` dans `tests/EmployeeManagement.Tests/TestResults/coverage/` ; `scripts/coverage-summary.py` publie un résumé lisible dans le résumé du job GitHub.
- **Couverture mesurée à la livraison** : **67,16 % de lignes / 60,33 % de branches** (API 81,81 %, Web 47,21 %, Models 95,83 %).

### 14.3 Tests de bout en bout et accessibilité (Playwright)

```bash
cd tests/e2e
npm install
npx playwright install --with-deps chromium
npm test
```

**31 tests, 0 échec** — l'API et le client Blazor sont démarrés automatiquement sur une **base SQLite dédiée** (`tests/e2e/.e2e-data/e2e.db`) : la base de développement n'est jamais touchée.

| Fichier | Nb | Couverture |
|---------|----|-----------|
| `authentication.spec.ts` | 4 | Redirection des pages protégées, identifiants invalides, connexion administrateur, déconnexion |
| `employees.spec.ts` | 6 | Annuaire, recherche, actions d'export, téléchargement XLSX et PDF, page de détail |
| `departments.spec.ts` | 4 | Liste, actions d'export, création, rejet d'un nom en doublon |
| `reports.spec.ts` | 3 | Statistiques, actions d'export, téléchargement PDF |
| `audit.spec.ts` | 4 | Accès par le menu, filtres, enregistrement d'une mutation, export CSV |
| `accessibility.spec.ts` | 9 | Audit **axe-core** WCAG 2.2 AA de 8 pages + navigation clavier |
| `browser-health.spec.ts` | 1 | **Vérification navigateur réelle (#30)** : Chromium + **CDP**, 11 pages, 0 erreur console/JS, 0 requête échouée, 0 réponse 5xx ; captures pleine page et métriques runtime attachées au rapport |

La session administrateur est préparée **une seule fois** par `global-setup.ts` (stockage `localStorage` partagé) : le endpoint `/api/auth/login`, limité à 10 requêtes/minute, reste ainsi hors du chemin critique des tests.

---

## 15. Conteneurisation et CI/CD

### 15.1 Docker Compose

```bash
docker compose up -d --wait
curl -fsSk https://localhost:8443/health/ready   # API en TLS
curl -fsSk https://localhost:7443/                # client Blazor en TLS
```

| Service | Image | Ports | Détails |
|---------|-------|-------|---------|
| `certificates` | `scripts/Dockerfile.tools` | — | Génère le certificat auto-signé (PEM + PKCS#12 pour Kestrel) dans le volume `certs`, puis s'arrête (`service_completed_successfully`). |
| `api` | `EmployeeManagement.Api/Dockerfile` (multi-étapes `mcr.microsoft.com/dotnet/aspnet:7.0`) | `5280` (HTTP → redirection), `8443` (TLS) | Kestrel en TLS (`Kestrel__Certificates__Default__Path`), `UseHsts()` + `UseHttpsRedirection()`, health check TLS `curl -fsSk https://localhost:8443/health/ready`, volumes `api-data`, `api-uploads`, `api-logs`, `certs` (lecture seule). |
| `web` | `EmployeeManagement.Web/Dockerfile` (SDK → `nginx:alpine`) | `5281` (HTTP → `301`), `7443` (TLS) | `nginx.conf` (TLS 1.2/1.3, HSTS, en-têtes de sécurité) + `docker-entrypoint.d/40-embed-api-url.sh` : l'URL de l'API (`https://localhost:8443/`) est injectée dans `appsettings.json` au démarrage via `API_BASE_URL`. |
| `backup` | `scripts/Dockerfile.tools` | — | Boucle `backup-loop.sh` : snapshot `.backup` de la base toutes les `86400 s`, gzip, `integrity_check`, **rétention 14 jours** (volume `api-backups`). |

Le client web attend que l'API soit `healthy` (`depends_on: service_healthy`) avant de démarrer ; l'API attend la fin du service `certificates`.

Variables d'environnement reconnues par la pile : `JWT_KEY`, `CORS_ALLOWED_ORIGINS`, `SEED_ADMIN_PASSWORD`, `DEMO_CREDENTIALS_ENABLED`, `DEMO_CREDENTIALS_USERNAME`, `DEMO_CREDENTIALS_PASSWORD`, `APP_NAME`, `MAIL_MAILER`, `MAIL_SCHEME`, `MAIL_HOST`, `MAIL_PORT`, `MAIL_USERNAME`, `MAIL_PASSWORD`, `MAIL_FROM_ADDRESS`, `MAIL_FROM_NAME`. Docker Compose lit le fichier `.env` local ; un `dotnet run` le charge également (hors environnement `Testing`), avec priorité aux variables d'environnement réelles et aux arguments de ligne de commande.

> Docker n'était pas installé sur la machine de développement : les images n'ont donc pas pu être construites localement. La validation est statique (fichiers + workflow CI) et le smoke test `docker compose` est exécuté par la CI.

### 15.2 Scripts d'exploitation

| Script | Rôle |
|--------|------|
| `scripts/generate-certificates.sh` | Produit `employee-management.crt`, `.key` (pour nginx) et `.pfx` (pour Kestrel) ; `CERT_DIR`, `CERT_NAME`, `CERT_CN`, `CERT_DAYS` paramétrables. |
| `scripts/backup-sqlite.sh` | Snapshot cohérent (`sqlite3 .backup`, compatible WAL), bascule de la copie en `journal_mode=DELETE`, `PRAGMA integrity_check`, compression gzip, purge des archives de plus de `RETENTION_DAYS` (14). |
| `scripts/restore-sqlite.sh` | Décompresse une archive, vérifie son intégrité, met l'ancienne base de côté (`.replaced-<timestamp>`) puis la remplace. |
| `scripts/backup-loop.sh` | Exécute `backup-sqlite.sh` toutes les `INTERVAL_SECONDS` secondes (service `backup`). |
| `scripts/coverage-summary.py` | Produit un résumé Markdown de la couverture Cobertura pour le résumé de job GitHub. |

### 15.3 GitHub Actions

Workflow : `.github/workflows/employee-management-ci.yml` (racine du dépôt, scope `TP10/EmployeeManagement`).

| Job | Contenu |
|-----|---------|
| `build-and-test` | `dotnet restore` / `build -warnaserror` / `dotnet test` **avec couverture et seuil appliqué** (`coverlet.msbuild`, 55 %), résumé de couverture dans le résumé du job, rapport publié en artefact `coverage-report` |
| `e2e` | `npm ci`, installation de Chromium, suite Playwright complète (E2E, accessibilité axe-core et **vérification navigateur réelle via CDP**), rapport HTML et captures publiés en artefact |
| `docker` | Construction des images API et Web via Buildx (cache GitHub Actions) |
| `compose-smoke-test` | `docker compose up -d --wait`, contrôle de `/health/ready` **en TLS**, contrôle de la redirection `307` de l'API et de la redirection `301` du client, exécution du service de sauvegarde, vidage des volumes |

---

## 16. Lancement de l'application

Ouvrir deux terminaux dans `EmployeeManagement/` :

### Terminal 1 — API REST (`http://localhost:5280`)

```bash
dotnet run --project EmployeeManagement.Api --launch-profile http
```

Swagger : `http://localhost:5280/swagger`

### Terminal 2 — Blazor WebAssembly (`http://localhost:5281`)

```bash
dotnet run --project EmployeeManagement.Web --launch-profile http
```

Application : `http://localhost:5281` — connexion avec le compte administrateur initial (`admin` / `Admin123!` par défaut, cf. section `Seed`).

> **Ports** : `5280` (API) et `5281` (Blazor) évitent les ports `5000`/`7000` occupés par macOS AirPlay Receiver. L'URL de l'API est configurée dans `EmployeeManagement.Web/wwwroot/appsettings.json`.

### Configuration SMTP locale (`.env`)

```bash
cp .env.example .env
# puis renseigner MAIL_HOST, MAIL_PORT, MAIL_USERNAME, MAIL_PASSWORD, MAIL_FROM_ADDRESS
```

Un `dotnet run` charge automatiquement le fichier `.env` (hors environnement `Testing`) ; Docker Compose le lit également. Priorité de résolution : arguments de ligne de commande > variables d'environnement réelles > `.env` > `appsettings.json` / `appsettings.{Environment}.json`. Sans `MAIL_HOST` (ou `Email:Host`), les messages sont écrits dans `logs/outbox` et aucun serveur SMTP n'est contacté.

Pour Gmail : `MAIL_HOST=smtp.gmail.com`, `MAIL_PORT=587`, `MAIL_SCHEME=null` (STARTTLS négocié sur le port 587) et un **mot de passe d'application** (pas le mot de passe principal du compte). Le fichier `.env` est ignoré par Git et ne doit jamais contenir de secret versionné. En développement, pour utiliser le relais local Mailpit à la place d'un vrai relais, renseigner `MAIL_HOST=127.0.0.1` et `MAIL_PORT=1025` dans `.env` (ou retirer les variables `MAIL_*`).

### Mode TLS (hors développement)

En environnement `Staging`/`Production`, l'API redirige le HTTP vers le HTTPS et sert le certificat Kestrel :

```bash
CERT_DIR=/tmp/certs CERT_NAME=employee-management CERT_CN=localhost sh scripts/generate-certificates.sh
ASPNETCORE_ENVIRONMENT=Staging \
ASPNETCORE_URLS="http://localhost:5280;https://localhost:8443" \
Kestrel__Certificates__Default__Path=/tmp/certs/employee-management.pfx \
dotnet run --project EmployeeManagement.Api --no-launch-profile
```

- `http://localhost:5280/health/ready` → **200** (les sondes sont exemptées de la redirection) ;
- `http://localhost:5280/api/v1/departments` → **307** vers `https://localhost:8443/api/v1/departments` ;
- `https://localhost:8443/health/ready` → **200** en JSON.

### Réinitialiser les données

```bash
rm EmployeeManagement.Api/employee_management.db*
# puis redémarrer l'API : le schéma (via les migrations) et les données de démonstration sont recréés
```

> Le fichier `.db` n'est **plus versionné** (`.gitignore` + `git rm --cached`) : il est créé au premier démarrage.

---

## 17. Limites connues

> Cette section résume les limites à haut niveau ; le backlog détaillé et priorisé se trouve au §3.

- **.NET 7.0** est en fin de support officiel, conservé volontairement pour respecter l'énoncé pédagogique.
- **Clé JWT de développement** : si `Jwt:Key` / `Jwt__Key` n'est pas fourni, un secret de secours codé en dur est utilisé ; à remplacer impérativement par un secret d'environnement en production.
- **E-mail** : la vérification d'inscription et la réinitialisation par lien sont implémentées. La configuration SMTP est résolue depuis `MAIL_*` / `Email:*` / `.env` ; sans `MAIL_HOST`, les messages sont écrits dans `logs/outbox`. En production, utiliser un relais dédié et un domaine d'expédition vérifié (SPF/DKIM).
- **Jetons côté client** : le JWT d'accès (15 min) et le refresh token (7 jours) sont stockés dans `localStorage` ; un stockage plus résistant au XSS (cookie `HttpOnly`) reste une piste.
- **CORS** : la politique est une liste blanche (`Cors:AllowedOrigins`) sans `AllowAnyOrigin` ; il faut pense à y ajouter l'origine HTTPS du client en production (`https://<hôte>:7443` dans la pile Docker).
- **i18n côté client** : dictionnaire simple, sans pluriels ni ressources `.resx` ; les messages de validation issus des `DataAnnotations` du modèle restent en anglais.
- **Certificats TLS** : la pile Docker génère des certificats **auto-signés** (TLS 1.2/1.3), valables pour le développement et la démonstration ; la production exige un certificat émis par une autorité de confiance.
- **Redirection HTTPS** : activée hors `Development` et `Testing` ; `/health*` en est volontairement exempt (les sondes HTTP de l'orchestrateur n'ont pas le certificat).
- **SQLite** : le mode WAL et la sauvegarde automatisée sont en place, mais la **rétention est de 14 jours** et les archives restent sur le volume de la machine : une réplication hors site reste à mettre en place.
- **Docker non vérifié localement** : les images et le smoke test `compose` n'ont pas pu être exécutés sur la machine de développement (Docker absent) ; ils le sont dans la CI.
- **Chrome DevTools MCP** : le serveur MCP n'est pas exposé dans l'environnement de développement ; la vérification navigateur réelle est donc réalisée avec **Chromium (Playwright) et une session Chrome DevTools Protocol** (`browser-health.spec.ts`) — erreurs console/JS, requêtes échouées, réponses 5xx, métriques et captures —, ce qui couvre le même besoin. La vérification via le MCP pourra être rejouée si l'outil est activé.

---

## 18. Documentation complémentaire

| Fichier | Contenu |
|---------|---------|
| [`documentation/LOOP_00_ENVIRONMENT_AUDIT.md`](documentation/LOOP_00_ENVIRONMENT_AUDIT.md) | Audit de l'environnement (OS, SDK, SQLite, ports) |
| [`documentation/LOOP_01_IMPLEMENTATION_PLAN.md`](documentation/LOOP_01_IMPLEMENTATION_PLAN.md) | Plan d'implémentation et décisions techniques |
| [`documentation/LOOP_02_ARCHITECTURE.md`](documentation/LOOP_02_ARCHITECTURE.md) | Architecture, schéma de données, endpoints |
| [`documentation/LOOP_03_TEST_REPORT.md`](documentation/LOOP_03_TEST_REPORT.md) | Rapport de compilation et de tests |
| [`documentation/LOOP_04_AUTO_PASS.md`](documentation/LOOP_04_AUTO_PASS.md) | Évaluation des gates de validation |
# TPEmploye
# TPEmploye
