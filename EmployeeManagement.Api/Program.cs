using Asp.Versioning;
using EmployeeManagement.Api.Configuration;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Api.Health;
using EmployeeManagement.Api.Middleware;
using EmployeeManagement.Api.Observability;
using EmployeeManagement.Api.Repositories;
using EmployeeManagement.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;

// Bootstrap logger used before the dependency injection container exists.
// A plain logger is used on purpose: the ReloadableLogger returned by
// Serilog.Extensions.Hosting.CreateBootstrapLogger() cannot be built twice in the
// same process, which breaks WebApplicationFactory based integration tests.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();

var isTestingEnvironment = false;

try
{
    var builder = WebApplication.CreateBuilder(args);
    isTestingEnvironment = builder.Environment.IsEnvironment("Testing");

    // A plain `dotnet run` does not read the `.env` file (only Docker Compose
    // does). Load it as a local configuration source so the MAIL_* variables
    // documented in `.env.example` are actually used outside Docker. Real
    // environment variables and command-line arguments keep precedence, and
    // the Testing environment is skipped: its deterministic file outbox must
    // never be replaced by a real relay.
    if (!isTestingEnvironment)
    {
        var dotEnv = DotEnvConfiguration.Load(
            builder.Environment.ContentRootPath,
            Directory.GetCurrentDirectory());

        var overrides = DotEnvConfiguration.SelectOverrides(
            dotEnv,
            Environment.GetEnvironmentVariable,
            args);

        if (overrides.Count > 0)
        {
            builder.Configuration.AddInMemoryCollection(overrides);
            Log.Information("Loaded {Count} setting(s) from the local .env file.", overrides.Count);
        }
    }

    builder.Services.AddSerilog((services, configuration) =>
    {
        configuration
            .ReadFrom.Configuration(builder.Configuration)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", "EmployeeManagement.Api")
            .WriteTo.Console();

        if (!isTestingEnvironment)
        {
            configuration.WriteTo.File(
                Path.Combine(builder.Environment.ContentRootPath, "logs", "employee-management-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: true);
        }
    });

    var rawConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? "Data Source=employee_management.db";

    var sqliteBuilder = new SqliteConnectionStringBuilder(rawConnectionString);
    if (!string.IsNullOrWhiteSpace(sqliteBuilder.DataSource)
        && !sqliteBuilder.DataSource.Equals(":memory:", StringComparison.OrdinalIgnoreCase)
        && !Path.IsPathRooted(sqliteBuilder.DataSource))
    {
        sqliteBuilder.DataSource = Path.Combine(builder.Environment.ContentRootPath, sqliteBuilder.DataSource);
    }

    // The interceptor enables the SQLite write-ahead log on every connection.
    builder.Services.AddSingleton(serviceProvider =>
        new SqlitePragmaInterceptor(
            serviceProvider.GetRequiredService<ILogger<SqlitePragmaInterceptor>>()));

    builder.Services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        options.UseSqlite(sqliteBuilder.ConnectionString)
               // Write-ahead logging: concurrent readers and a single writer.
               .AddInterceptors(serviceProvider.GetRequiredService<SqlitePragmaInterceptor>()));

    builder.Services.AddScoped<IDepartmentRepository, DepartmentRepository>();
    builder.Services.AddScoped<IEmployeeRepository, EmployeeRepository>();
    builder.Services.AddSingleton<IEmployeePhotoService, EmployeePhotoService>();
    builder.Services.AddScoped<IAuthService, AuthService>();
    builder.Services.AddScoped<IAuthTokenService, AuthTokenService>();

    // The mail settings are resolved once, on the first use, from the
    // configuration: the flat MAIL_* aliases, the canonical Email section or
    // the legacy Email:Smtp sub-section. The resolution is deferred so the
    // final configuration (environment variables, host overrides) is always
    // taken into account.
    builder.Services.AddSingleton(serviceProvider =>
        MailConfiguration.Resolve(serviceProvider.GetRequiredService<IConfiguration>()));
    builder.Services.AddSingleton<IEmailSender, EmailSender>();
    builder.Services.AddScoped<IAccountEmailService, AccountEmailService>();
    builder.Services.AddScoped<IAuditService, AuditService>();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddSingleton<RequestMetrics>();

    if (!builder.Environment.IsEnvironment("Testing"))
    {
        builder.Services.AddHostedService<MaintenanceHostedService>();
    }

    builder.Services.AddCors(options =>
    {
        // Les origines autorisées sont toujours explicites : la politique ne
        // retombe jamais sur AllowAnyOrigin. En production, aligner la section
        // Cors:AllowedOrigins (variable Cors__AllowedOrigins) sur l'URL réelle
        // du front, séparée par des virgules.
        var allowedOrigins = CorsConfiguration.ResolveAllowedOrigins(builder.Configuration);

        options.AddPolicy(CorsConfiguration.PolicyName, policy =>
            policy.WithOrigins(allowedOrigins.ToArray())
                  .AllowAnyMethod()
                  .AllowAnyHeader());
    });

    // Brute-force protection for authentication endpoints.
    // Disabled in the Testing environment so integration tests can exercise auth repeatedly.
    if (!builder.Environment.IsEnvironment("Testing"))
    {
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy("auth", httpContext =>
            {
                var partitionKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
            });
        });
    }

    // JWT Authentication
    var jwtSection = builder.Configuration.GetSection("Jwt");
    var secretKey = jwtSection["Key"] ?? "YourSuperSecretKeyThatIsAtLeast32CharactersLong!!";
    var issuer = jwtSection["Issuer"] ?? "EmployeeManagementApi";
    var audience = jwtSection["Audience"] ?? "EmployeeManagementClient";

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };

        // Revoked access tokens and the per-user TokensValidAfter watermark are
        // checked on every authenticated request, so a logout or password change
        // takes effect immediately instead of waiting for the JWT to expire.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var principal = context.Principal;
                var userIdValue = principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!int.TryParse(userIdValue, out var userId))
                {
                    return;
                }

                var issuedAt = ReadIssuedAt(principal);
                if (!issuedAt.HasValue)
                {
                    return;
                }

                var jti = FindClaimValue(principal, JwtRegisteredClaimNames.Jti) ?? string.Empty;
                var tokenService = context.HttpContext.RequestServices
                    .GetRequiredService<IAuthTokenService>();

                if (await tokenService.IsAccessTokenRevokedAsync(userId, jti, issuedAt.Value))
                {
                    context.Fail("The access token was revoked.");
                }
            },
            // The authentication failures are described with the same RFC 7807
            // payload as the other errors instead of an empty body.
            OnChallenge = async context =>
            {
                context.HandleResponse();

                await WriteAuthenticationProblemAsync(
                    context.HttpContext,
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "A valid bearer token is required to access this resource.",
                    "https://tools.ietf.org/html/rfc9110#section-15.5.1");
            },
            OnForbidden = async context =>
            {
                await WriteAuthenticationProblemAsync(
                    context.HttpContext,
                    StatusCodes.Status403Forbidden,
                    "Forbidden",
                    "The authenticated account is not allowed to access this resource.",
                    "https://tools.ietf.org/html/rfc9110#section-15.5.4");
            }
        };
    });

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
        options.AddPolicy("UserOrAdmin", policy => policy.RequireRole("User", "Admin"));
    });

    // API versioning: /api/v1/... is the canonical surface, /api/... stays as a
    // backwards-compatible alias so existing clients keep working.
    builder.Services.AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = ApiVersionReader.Combine(
            new UrlSegmentApiVersionReader(),
            new QueryStringApiVersionReader("api-version"));
    })
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'V";
        options.SubstituteApiVersionInUrl = true;
    });

    builder.Services.AddHealthChecks()
        .AddCheck<SqliteHealthCheck>("database", tags: new[] { "ready", "database" })
        .AddCheck<PhotoStorageHealthCheck>("photo-storage", tags: new[] { "ready", "storage" });

    builder.Services.AddProblemDetails(options =>
    {
        // A trace identifier correlates a client error with the server logs.
        options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Extensions["traceId"] =
                Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
        };
    });

    builder.Services.AddControllers(options =>
    {
        // Every error response is normalized into an RFC 7807 payload.
        options.Filters.Add<ProblemDetailsResultFilter>();
    });
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
        {
            Title = "EmployeeManagement.Api",
            Version = "v1"
        });

        c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
            Scheme = "Bearer",
            BearerFormat = "JWT",
            In = Microsoft.OpenApi.Models.ParameterLocation.Header,
            Description = "Enter 'Bearer' [space] and then your valid token.\n\nExample: \"Bearer eyJhbG...\""
        });
        c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
        {
            {
                new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                {
                    Reference = new Microsoft.OpenApi.Models.OpenApiReference
                    {
                        Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                        Id = "Bearer"
                    }
                },
                Array.Empty<string>()
            }
        });
    });

    var app = builder.Build();

    var mailSettings = app.Services.GetRequiredService<MailSettings>();
    if (mailSettings.IsSmtpConfigured)
    {
        var security = mailSettings.UsesImplicitTls
            ? "implicit TLS"
            : mailSettings.RequiresStartTls ? "STARTTLS" : "opportunistic STARTTLS";
        Log.Information(
            "SMTP delivery enabled through {Host}:{Port} ({Security}).",
            mailSettings.Host,
            mailSettings.Port,
            security);
    }
    else
    {
        Log.Warning(
            "No SMTP relay configured; transactional emails will be written to the outbox at {OutboxDirectory}.",
            mailSettings.OutboxDirectory);
    }

    var webRootPath = !string.IsNullOrWhiteSpace(app.Environment.WebRootPath)
        ? app.Environment.WebRootPath
        : Path.Combine(app.Environment.ContentRootPath, "wwwroot");
    Directory.CreateDirectory(Path.Combine(webRootPath, "uploads", "employees"));

    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("EmployeeManagement.Database");
        await DbInitializer.InitializeAsync(dbContext, authService, app.Configuration, logger);
    }

    // Outermost middleware: an unhandled exception becomes a ProblemDetails
    // response instead of an empty 500.
    app.UseMiddleware<GlobalExceptionMiddleware>();

    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }
    else if (!app.Environment.IsEnvironment("Testing"))
    {
        // HSTS asks the browser to only use TLS for this host, then the plain
        // HTTP requests are redirected to the encrypted endpoint.
        app.UseHsts();

        // The health probes stay reachable over plain HTTP: the orchestrator
        // checks the container without holding the TLS certificate.
        app.UseWhen(
            context => !context.Request.Path.StartsWithSegments("/health"),
            branch => branch.UseHttpsRedirection());
    }

    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(webRootPath)
    });

    app.UseCors(CorsConfiguration.PolicyName);

    if (!app.Environment.IsEnvironment("Testing"))
    {
        app.UseRateLimiter();
    }

    // Collects the request counters exposed by the /metrics endpoint.
    app.Use(async (context, next) =>
    {
        var metrics = context.RequestServices.GetRequiredService<RequestMetrics>();
        var startedAt = Stopwatch.GetTimestamp();

        try
        {
            await next();
        }
        finally
        {
            var endpoint = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText
                ?? context.Request.Path.Value
                ?? "unknown";

            metrics.Record(endpoint, context.Response.StatusCode, Stopwatch.GetTimestamp() - startedAt);
        }
    });

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        Predicate = _ => true,
        ResponseWriter = WriteHealthResponseAsync
    });

    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = _ => false,
        ResponseWriter = WriteHealthResponseAsync
    });

    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = WriteHealthResponseAsync
    });

    app.MapGet("/metrics", (RequestMetrics metrics) => Results.Text(
        metrics.RenderPrometheus(),
        "text/plain; version=0.0.4"));

    app.Run();
}
catch (Exception ex) when (ex.GetType().Name == "StopTheHostException")
{
    // Raised by the test host to abort the first host-building pass. Not an error.
    throw;
}
catch (Exception ex)
{
    Log.Fatal(ex, "The EmployeeManagement API terminated unexpectedly.");
    throw;
}
finally
{
    // The static logger is shared by every host built inside the test process,
    // so it must not be flushed while integration tests are still running.
    if (!isTestingEnvironment)
    {
        Log.CloseAndFlush();
    }
}

/// <summary>
/// Writes an authentication failure with the RFC 7807 payload used by the rest
/// of the API. The <c>traceId</c> extension is added by the problem details
/// service, exactly like for the errors raised by the controllers.
/// </summary>
static async Task WriteAuthenticationProblemAsync(
    HttpContext context,
    int statusCode,
    string title,
    string detail,
    string type)
{
    context.Response.StatusCode = statusCode;

    var problemDetailsService = context.RequestServices.GetRequiredService<IProblemDetailsService>();

    await problemDetailsService.WriteAsync(new ProblemDetailsContext
    {
        HttpContext = context,
        ProblemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Type = type,
            Instance = context.Request.Path
        }
    });
}

static Task WriteHealthResponseAsync(HttpContext context, HealthReport report){
    context.Response.ContentType = "application/json; charset=utf-8";

    var payload = new
    {
        status = report.Status.ToString(),
        totalDurationMilliseconds = report.TotalDuration.TotalMilliseconds,
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            description = entry.Value.Description,
            durationMilliseconds = entry.Value.Duration.TotalMilliseconds
        })
    };

    return context.Response.WriteAsync(JsonSerializer.Serialize(
        payload,
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
}

static string? FindClaimValue(ClaimsPrincipal? principal, string claimType)
{
    if (principal == null)
    {
        return null;
    }

    return principal.FindFirst(claimType)?.Value
           ?? principal.Claims.FirstOrDefault(claim =>
               claim.Type.Equals(claimType, StringComparison.OrdinalIgnoreCase)
               || claim.Type.EndsWith("/" + claimType, StringComparison.OrdinalIgnoreCase))?.Value;
}

static DateTime? ReadIssuedAt(ClaimsPrincipal? principal)
{
    var milliseconds = FindClaimValue(
        principal,
        AuthTokenService.IssuedAtMillisecondsClaim);

    if (long.TryParse(milliseconds, out var unixMilliseconds))
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).UtcDateTime;
    }

    var seconds = FindClaimValue(principal, JwtRegisteredClaimNames.Iat);
    if (long.TryParse(seconds, out var unixSeconds))
    {
        return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime;
    }

    return null;
}

public partial class Program { }
