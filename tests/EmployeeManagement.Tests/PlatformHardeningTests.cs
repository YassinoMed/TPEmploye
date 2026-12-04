using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Api.Middleware;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EmployeeManagement.Tests;

/// <summary>
/// Covers the hardening delivered by the last iteration: RFC 7807 error
/// payloads, the EF Core migration pipeline (including the baseline of the
/// legacy databases) and the SQLite pragmas.
/// </summary>
public class PlatformHardeningTests
{
    // ------------------------------------------------------- ProblemDetails

    [Fact]
    public async Task ExceptionMiddleware_ReturnsAProblemPayload_WhenThePipelineThrows()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/employees";
        context.Request.Method = "GET";
        context.Response.Body = new MemoryStream();

        var problemDetailsService = new RecordingProblemDetailsService();
        var middleware = new GlobalExceptionMiddleware(
            _ => throw new InvalidOperationException("The database is on fire."),
            NullLogger<GlobalExceptionMiddleware>.Instance,
            problemDetailsService);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);

        var problem = problemDetailsService.Written;
        Assert.NotNull(problem);
        Assert.Equal(500, problem!.Status);
        Assert.Equal("An unexpected error occurred.", problem.Title);

        // The original exception message must never leak to the caller.
        Assert.DoesNotContain("on fire", problem.Detail ?? string.Empty);
    }

    [Fact]
    public async Task ExceptionMiddleware_KeepsTheResponseUntouched_WhenItHasAlreadyStarted()
    {
        var context = new DefaultHttpContext
        {
            Response = { Body = new MemoryStream() }
        };
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());

        var middleware = new GlobalExceptionMiddleware(
            _ => throw new InvalidOperationException("Too late."),
            NullLogger<GlobalExceptionMiddleware>.Instance,
            new RecordingProblemDetailsService());

        // The response has already started: the middleware cannot rewrite it and
        // must let the exception bubble up.
        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));
    }

    [Fact]
    public async Task ResultFilter_ConvertsAStringErrorIntoAProblemPayload()
    {
        var objectResult = new ObjectResult("Department not found.") { StatusCode = 404 };
        var context = new ActionContext(
            new DefaultHttpContext(),
            new RouteData(),
            new ActionDescriptor(),
            new ModelStateDictionary());

        var filterContext = new ResultExecutingContext(
            context,
            new List<IFilterMetadata>(),
            objectResult,
            new object());

        var executed = false;
        await new ProblemDetailsResultFilter().OnResultExecutionAsync(
            filterContext,
            () =>
            {
                executed = true;
                return Task.FromResult(new ResultExecutedContext(
                    context,
                    new List<IFilterMetadata>(),
                    objectResult,
                    new object()));
            });

        Assert.True(executed);

        var problem = Assert.IsType<ProblemDetails>(objectResult.Value);
        Assert.Equal(404, problem.Status);
        Assert.Equal("Not Found", problem.Title);
        Assert.Equal("Department not found.", problem.Detail);

        // The legacy member is preserved for the existing clients.
        var legacyError = problem.Extensions["error"];
        Assert.NotNull(legacyError);
        Assert.Equal("Department not found.", legacyError.ToString());
        Assert.Contains("application/problem+json", objectResult.ContentTypes);
    }

    [Fact]
    public async Task ResultFilter_ConvertsTheModelStateIntoAValidationProblem()
    {
        var modelState = new ModelStateDictionary();
        modelState.AddModelError("FirstName", "First name is required.");
        modelState.AddModelError("Email", "The email address is not valid.");

        var objectResult = new ObjectResult(modelState) { StatusCode = 400 };
        var context = new ActionContext(
            new DefaultHttpContext(),
            new RouteData(),
            new ActionDescriptor(),
            new ModelStateDictionary());

        var filterContext = new ResultExecutingContext(
            context,
            new List<IFilterMetadata>(),
            objectResult,
            new object());

        await new ProblemDetailsResultFilter().OnResultExecutionAsync(
            filterContext,
            () => Task.FromResult(new ResultExecutedContext(
                context,
                new List<IFilterMetadata>(),
                objectResult,
                new object())));

        var validation = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        Assert.Equal(400, validation.Status);
        Assert.True(validation.Errors.ContainsKey("FirstName"));
        Assert.True(validation.Errors.ContainsKey("Email"));
    }

    [Fact]
    public async Task ResultFilter_LeavesTheSuccessfulResponsesUntouched()
    {
        var payload = new { id = 1 };
        var objectResult = new ObjectResult(payload) { StatusCode = 200 };
        var context = new ActionContext(
            new DefaultHttpContext(),
            new RouteData(),
            new ActionDescriptor(),
            new ModelStateDictionary());

        var filterContext = new ResultExecutingContext(
            context,
            new List<IFilterMetadata>(),
            objectResult,
            new object());

        await new ProblemDetailsResultFilter().OnResultExecutionAsync(
            filterContext,
            () => Task.FromResult(new ResultExecutedContext(
                context,
                new List<IFilterMetadata>(),
                objectResult,
                new object())));

        Assert.Same(payload, objectResult.Value);
    }

    // ----------------------------------------------------------- Migrations

    [Fact]
    public async Task Bootstrapper_RecordsTheMigrationHistory_OnAFreshDatabase()
    {
        var dbPath = CreateTemporaryDatabasePath();

        try
        {
            await using var context = CreateContext(dbPath);
            await DatabaseBootstrapper.MigrateAsync(context, NullLogger.Instance);

            var applied = context.Database.GetAppliedMigrations().ToList();
            Assert.NotEmpty(applied);
            Assert.Equal(applied.Count, context.Database.GetMigrations().Count());

            // The schema described by the migrations really exists.
            Assert.True(await TableExistsAsync(context, "Users"));
            Assert.True(await TableExistsAsync(context, "UserTokens"));
            Assert.True(await TableExistsAsync(context, "RevokedAccessTokens"));
            Assert.True(await TableExistsAsync(context, "__EFMigrationsHistory"));
        }
        finally
        {
            DeleteDatabaseFiles(dbPath);
        }
    }

    [Fact]
    public async Task Bootstrapper_BaselinesALegacyDatabase_AndKeepsItsRows()
    {
        var dbPath = CreateTemporaryDatabasePath();

        try
        {
            // The legacy database was created by "EnsureCreated": the tables
            // exist but the migration history does not.
            await using (var legacyContext = CreateContext(dbPath))
            {
                var firstMigration = legacyContext.Database.GetMigrations().First();
                var migrator = legacyContext.GetService<IMigrator>();
                await migrator.MigrateAsync(firstMigration);

                // The history table is dropped to reproduce a database that
                // predates the migration pipeline.
                await legacyContext.Database.ExecuteSqlRawAsync(
                    "DROP TABLE \"__EFMigrationsHistory\";");

                legacyContext.Departments.Add(new EmployeeManagement.Models.Department
                {
                    DepartmentName = "Legacy department"
                });
                await legacyContext.SaveChangesAsync();
            }

            await using (var context = CreateContext(dbPath))
            {
                await DatabaseBootstrapper.MigrateAsync(context, NullLogger.Instance);

                var applied = context.Database.GetAppliedMigrations().ToList();
                Assert.NotEmpty(applied);

                // The data of the legacy installation is preserved.
                Assert.Single(context.Departments);
                Assert.Equal("Legacy department", context.Departments.Single().DepartmentName);

                // The authentication tables have been created by the migrations.
                Assert.True(await TableExistsAsync(context, "UserTokens"));
                Assert.True(await TableExistsAsync(context, "RevokedAccessTokens"));
            }
        }
        finally
        {
            DeleteDatabaseFiles(dbPath);
        }
    }

    [Fact]
    public async Task Bootstrapper_BaselinesEveryMigration_WhenTheDatabaseAlreadyHasTheFinalSchema()
    {
        var dbPath = CreateTemporaryDatabasePath();

        try
        {
            // A database created by a recent "EnsureCreated" run already has the
            // final schema but no migration history.
            await using (var legacyContext = CreateContext(dbPath))
            {
                legacyContext.Database.EnsureCreated();

                legacyContext.Departments.Add(new EmployeeManagement.Models.Department
                {
                    DepartmentName = "Recent department"
                });
                await legacyContext.SaveChangesAsync();
            }

            await using (var context = CreateContext(dbPath))
            {
                await DatabaseBootstrapper.MigrateAsync(context, NullLogger.Instance);

                var applied = context.Database.GetAppliedMigrations().ToList();
                Assert.Equal(context.Database.GetMigrations().Count(), applied.Count);

                Assert.Single(context.Departments);
                Assert.Equal("Recent department", context.Departments.Single().DepartmentName);
            }
        }
        finally
        {
            DeleteDatabaseFiles(dbPath);
        }
    }

    [Fact]
    public async Task Bootstrapper_IsIdempotent_WhenItRunsTwice()
    {
        var dbPath = CreateTemporaryDatabasePath();

        try
        {
            await using var context = CreateContext(dbPath);

            await DatabaseBootstrapper.MigrateAsync(context, NullLogger.Instance);
            var first = context.Database.GetAppliedMigrations().ToList();

            await DatabaseBootstrapper.MigrateAsync(context, NullLogger.Instance);
            var second = context.Database.GetAppliedMigrations().ToList();

            Assert.Equal(first, second);
        }
        finally
        {
            DeleteDatabaseFiles(dbPath);
        }
    }

    // ---------------------------------------------------------------- SQLite

    [Fact]
    public void PragmaInterceptor_EnablesTheWriteAheadLog()
    {
        var dbPath = CreateTemporaryDatabasePath();

        try
        {
            using (var connection = new SqliteConnection($"Data Source={dbPath}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE Probe (Id INTEGER PRIMARY KEY);";
                command.ExecuteNonQuery();
            }

            using (var connection = new SqliteConnection($"Data Source={dbPath}"))
            {
                connection.Open();
                SqlitePragmaInterceptor.EnableWriteAheadLog(connection);

                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA journal_mode;";
                Assert.Equal("wal", command.ExecuteScalar()?.ToString());
            }
        }
        finally
        {
            DeleteDatabaseFiles(dbPath);
        }
    }

    [Fact]
    public async Task PragmaInterceptor_AppliesTheConnectionSettings_WhenTheConnectionOpens()
    {
        var dbPath = CreateTemporaryDatabasePath();

        try
        {
            await using var context = CreateContext(dbPath);
            await context.Database.OpenConnectionAsync();

            var connection = (SqliteConnection)context.Database.GetDbConnection();

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA busy_timeout;";
                Assert.Equal(
                    SqlitePragmaInterceptor.DefaultBusyTimeoutSeconds * 1000,
                    Convert.ToInt32(command.ExecuteScalar()));
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA synchronous;";
                // NORMAL is the value 1.
                Assert.Equal(1, Convert.ToInt32(command.ExecuteScalar()));
            }
        }
        finally
        {
            DeleteDatabaseFiles(dbPath);
        }
    }

    // ------------------------------------------------------------- Helpers

    private static AppDbContext CreateContext(string dbPath)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .AddInterceptors(new SqlitePragmaInterceptor())
            .Options;

        return new AppDbContext(options);
    }

    private static async Task<bool> TableExistsAsync(AppDbContext context, string table)
    {
        var connection = context.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync();
        }

        try
        {
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "$name";
            parameter.Value = table;
            command.Parameters.Add(parameter);

            return Convert.ToInt64(command.ExecuteScalar()) > 0;
        }
        finally
        {
            if (shouldClose)
            {
                connection.Close();
            }
        }
    }

    private static string CreateTemporaryDatabasePath() =>
        Path.Combine(Path.GetTempPath(), $"emp_mgmt_hardening_{Guid.NewGuid():N}.db");

    private static void DeleteDatabaseFiles(string dbPath)
    {
        foreach (var path in new[] { dbPath, $"{dbPath}-wal", $"{dbPath}-shm" })
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // The file handle is still open: the temporary file is left in place.
            }
        }
    }

    private static async Task<string> ReadBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return await reader.ReadToEndAsync();
    }

    /// <summary>
    /// Response feature that pretends the response has already started.
    /// </summary>
    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = StatusCodes.Status200OK;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = Stream.Null;
        public bool HasStarted => true;
        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }

    /// <summary>
    /// Captures the payload written by the problem details service.
    /// </summary>
    private sealed class RecordingProblemDetailsService : IProblemDetailsService
    {
        public ProblemDetails? Written { get; private set; }

        public ValueTask WriteAsync(ProblemDetailsContext context)
        {
            Written = context.ProblemDetails;

            context.HttpContext.Response.ContentType = "application/problem+json";
            return ValueTask.CompletedTask;
        }

        public ValueTask WriteAsync(Stream responseBody, ProblemDetailsContext context)
        {
            Written = context.ProblemDetails;
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>
/// Checks that the HTTP surface of the API answers with the RFC 7807 payloads.
/// </summary>
public class ProblemDetailsIntegrationTests : IClassFixture<CustomApiFactory>
{
    private readonly HttpClient _client;

    public ProblemDetailsIntegrationTests(CustomApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task UnauthenticatedRequest_ReturnsAProblemPayload()
    {
        var response = await _client.GetAsync("/api/departments");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal(401, root.GetProperty("status").GetInt32());
        Assert.Equal("Unauthorized", root.GetProperty("title").GetString());
        Assert.Contains("traceId", root.EnumerateObject().Select(property => property.Name));
    }

    [Fact]
    public async Task InvalidPayload_ReturnsAValidationProblem()
    {
        var login = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "admin",
            Password = "Admin123!"
        });
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.PostAsJsonAsync("/api/employees", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.True(root.TryGetProperty("errors", out _));
    }
}
