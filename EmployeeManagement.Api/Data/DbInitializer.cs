using EmployeeManagement.Api.Configuration;
using EmployeeManagement.Api.Services;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EmployeeManagement.Api.Data;

/// <summary>
/// Idempotent SQLite database initializer that creates missing schema and seeds initial data once.
/// Never drops or recreates an existing database.
/// </summary>
public static class DbInitializer
{
    private static readonly string[] DefaultDepartmentNames =
    {
        "IT",
        "HR",
        "Finance",
        "Marketing",
        "Sales"
    };

    /// <summary>
    /// Committed PNG thumbnails shipped for the demo SVG photos. The employee list
    /// uses them instead of falling back to the default avatar.
    /// </summary>
    private static readonly Dictionary<string, string> SeedThumbnails = new(StringComparer.OrdinalIgnoreCase)
    {
        ["images/john.svg"] = "images/thumbnails/john_thumb.png",
        ["images/sam.svg"] = "images/thumbnails/sam_thumb.png",
        ["images/mary.svg"] = "images/thumbnails/mary_thumb.png",
        ["images/sara.svg"] = "images/thumbnails/sara_thumb.png"
    };

    /// <summary>
    /// Synchronous compatibility overload used by startup code and tests.
    /// </summary>
    public static void Initialize(
        AppDbContext context,
        IAuthService? authService = null,
        IConfiguration? configuration = null,
        ILogger? logger = null)
    {
        InitializeAsync(context, authService, configuration, logger).GetAwaiter().GetResult();
    }

    public static async Task InitializeAsync(
        AppDbContext context,
        IAuthService? authService = null,
        IConfiguration? configuration = null,
        ILogger? logger = null)
    {
        var settings = SeedSettings.FromConfiguration(configuration ?? EmptyConfiguration());

        // The schema is owned by the EF Core migrations: EnsureCreated is never
        // used because it cannot evolve an existing database.
        await DatabaseBootstrapper.MigrateAsync(context, logger ?? NullLogger.Instance);

        var existingDepartments = context.Departments.ToList();
        var hadExistingDepartments = existingDepartments.Count > 0;

        foreach (var deptName in DefaultDepartmentNames)
        {
            if (!existingDepartments.Any(d =>
                    string.Equals(d.DepartmentName, deptName, StringComparison.OrdinalIgnoreCase)))
            {
                var department = new Department { DepartmentName = deptName };
                context.Departments.Add(department);
                existingDepartments.Add(department);
            }
        }

        if (context.ChangeTracker.HasChanges())
        {
            context.SaveChanges();
        }

        // Seed initial demo employees only on initial empty database setup.
        if (!hadExistingDepartments && !context.Employees.Any())
        {
            var deptByName = context.Departments
                .ToDictionary(d => d.DepartmentName, d => d.DepartmentId, StringComparer.OrdinalIgnoreCase);

            var initialEmployees = new List<Employee>
            {
                new()
                {
                    FirstName = "Amine",
                    LastName = "Trabelsi",
                    Email = "amine.trabelsi@company.com",
                    DateOfBirth = new DateTime(1985, 10, 5),
                    Gender = Gender.Male,
                    DepartmentId = deptByName["IT"],
                    PhotoPath = "images/john.svg",
                    PhotoThumbnailPath = SeedThumbnails["images/john.svg"]
                },
                new()
                {
                    FirstName = "Fatma",
                    LastName = "Ben Ali",
                    Email = "fatma.benali@company.com",
                    DateOfBirth = new DateTime(1988, 12, 22),
                    Gender = Gender.Female,
                    DepartmentId = deptByName["HR"],
                    PhotoPath = "images/sam.svg",
                    PhotoThumbnailPath = SeedThumbnails["images/sam.svg"]
                },
                new()
                {
                    FirstName = "Youssef",
                    LastName = "Gharbi",
                    Email = "youssef.gharbi@company.com",
                    DateOfBirth = new DateTime(1992, 11, 11),
                    Gender = Gender.Male,
                    DepartmentId = deptByName["Finance"],
                    PhotoPath = "images/mary.svg",
                    PhotoThumbnailPath = SeedThumbnails["images/mary.svg"]
                },
                new()
                {
                    FirstName = "Aïcha",
                    LastName = "Kefi",
                    Email = "aicha.kefi@company.com",
                    DateOfBirth = new DateTime(1994, 3, 18),
                    Gender = Gender.Female,
                    DepartmentId = deptByName["Marketing"],
                    PhotoPath = "images/sara.svg",
                    PhotoThumbnailPath = SeedThumbnails["images/sara.svg"]
                }
            };

            context.Employees.AddRange(initialEmployees);
            context.SaveChanges();
        }
        else
        {
            // Backfill thumbnails on databases seeded before they were shipped.
            var seededEmployees = context.Employees
                .Where(e => e.PhotoThumbnailPath == null)
                .ToList();

            var changed = false;
            foreach (var employee in seededEmployees)
            {
                if (SeedThumbnails.TryGetValue(employee.PhotoPath, out var thumbnailPath))
                {
                    employee.PhotoThumbnailPath = thumbnailPath;
                    changed = true;
                }
            }

            if (changed)
            {
                context.SaveChanges();
            }
        }

        // Seed a default admin user if no users exist. The seeded account is
        // confirmed immediately because there is no mailbox to verify.
        if (authService != null && !context.Users.Any())
        {
            if (string.IsNullOrWhiteSpace(settings.AdminPassword))
            {
                logger?.LogError(
                    "No administrator was seeded because Seed:AdminPassword is missing. "
                    + "Set the Seed__AdminPassword environment variable to bootstrap the first administrator.");
            }
            else
            {
                var outcome = await authService.Register(
                    settings.AdminUsername,
                    settings.AdminPassword,
                    email: null,
                    role: "Admin",
                    requireEmailVerification: false);

                if (outcome.Error is not null)
                {
                    logger?.LogError("The administrator account could not be created: {Error}", outcome.Error);
                }
            }
        }

        // Optional demonstration account. It stays disabled until the operator
        // explicitly turns it on, so no demo credential leaks by default.
        if (authService != null && settings.HasUsableDemoCredentials)
        {
            var demoUsername = settings.DemoUsername!.Trim();
            var alreadyExists = await context.Users
                .AnyAsync(u => u.Username.ToLower() == demoUsername.ToLower());

            if (!alreadyExists)
            {
                var outcome = await authService.Register(
                    demoUsername,
                    settings.DemoPassword!,
                    email: null,
                    role: "Admin",
                    requireEmailVerification: false);

                if (outcome.Error is null)
                {
                    logger?.LogWarning(
                        "The demonstration account '{Username}' is enabled and its credentials are displayed "
                        + "on the login page. Disable DemoCredentials:Enabled before going live.",
                        demoUsername);
                }
                else
                {
                    logger?.LogError("The demonstration account could not be created: {Error}", outcome.Error);
                }
            }
        }
    }

    private static IConfiguration EmptyConfiguration() => new ConfigurationBuilder().Build();
}
