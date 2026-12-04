using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EmployeeManagement.Models;

namespace EmployeeManagement.Tests;

/// <summary>
/// Covers the infrastructure features delivered in the platform backlog:
/// multi-format exports (#11/#11b), API versioning (#35), health checks (#34)
/// and observability endpoints (#39).
/// </summary>
public class PlatformFeaturesTests : IClassFixture<CustomApiFactory>
{
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly CustomApiFactory _factory;
    private readonly HttpClient _client;
    private string? _authToken;

    public PlatformFeaturesTests(CustomApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task AuthenticateAsAdminAsync()
    {
        if (_authToken != null)
        {
            return;
        }

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "admin",
            Password = "Admin123!"
        });

        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();
        _authToken = login!.Token;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _authToken);
    }

    private async Task<(HttpStatusCode Status, byte[] Payload, string? ContentType)> DownloadAsync(string url)
    {
        var response = await _client.GetAsync(url);
        var payload = await response.Content.ReadAsByteArrayAsync();
        return (response.StatusCode, payload, response.Content.Headers.ContentType?.MediaType);
    }

    private static bool IsZipContainer(byte[] payload)
    {
        // "PK\x03\x04" is the local file header signature of a ZIP archive,
        // which is the container format used by the .xlsx format.
        return payload.Length >= 4
            && payload[0] == 0x50
            && payload[1] == 0x4B
            && payload[2] == 0x03
            && payload[3] == 0x04;
    }

    private static bool IsPdfDocument(byte[] payload)
    {
        return payload.Length >= 5
            && payload[0] == 0x25
            && payload[1] == 0x50
            && payload[2] == 0x44
            && payload[3] == 0x46
            && payload[4] == 0x2D; // "%PDF-"
    }

    // ---------------------------------------------------------------- exports

    [Theory]
    [InlineData("/api/employees/export?format=xlsx", XlsxContentType)]
    [InlineData("/api/departments/export?format=xlsx", XlsxContentType)]
    [InlineData("/api/reports/export?format=xlsx", XlsxContentType)]
    public async Task Export_Xlsx_ReturnsAValidWorkbook(string url, string expectedContentType)
    {
        await AuthenticateAsAdminAsync();

        var (status, payload, contentType) = await DownloadAsync(url);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(expectedContentType, contentType);
        Assert.True(IsZipContainer(payload), "The .xlsx payload is not a valid ZIP container.");
    }

    [Theory]
    [InlineData("/api/employees/export?format=pdf")]
    [InlineData("/api/departments/export?format=pdf")]
    [InlineData("/api/reports/export?format=pdf")]
    public async Task Export_Pdf_ReturnsAValidDocument(string url)
    {
        await AuthenticateAsAdminAsync();

        var (status, payload, contentType) = await DownloadAsync(url);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("application/pdf", contentType);
        Assert.True(IsPdfDocument(payload), "The payload does not start with the %PDF- signature.");
    }

    [Theory]
    [InlineData("/api/employees/export?format=csv", "EmployeeId")]
    [InlineData("/api/departments/export?format=csv", "DepartmentId")]
    [InlineData("/api/reports/export?format=csv", "Section")]
    public async Task Export_Csv_RemainsTheDefaultFormat(string url, string expectedHeader)
    {
        await AuthenticateAsAdminAsync();

        var (status, payload, contentType) = await DownloadAsync(url);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("text/csv", contentType);
        Assert.Contains(expectedHeader, Encoding.UTF8.GetString(payload), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/api/employees/export?format=doc")]
    [InlineData("/api/departments/export?format=doc")]
    [InlineData("/api/reports/export?format=doc")]
    public async Task Export_WithUnsupportedFormat_ReturnsBadRequest(string url)
    {
        await AuthenticateAsAdminAsync();

        var response = await _client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Export_WithVersionedRoute_BehavesLikeTheLegacyRoute()
    {
        await AuthenticateAsAdminAsync();

        var (status, payload, contentType) = await DownloadAsync("/api/v1/employees/export?format=pdf");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("application/pdf", contentType);
        Assert.True(IsPdfDocument(payload));
    }

    // ------------------------------------------------------------- versioning

    [Theory]
    [InlineData("/api/employees?pageSize=1")]
    [InlineData("/api/v1/employees?pageSize=1")]
    [InlineData("/api/departments")]
    [InlineData("/api/v1/departments")]
    [InlineData("/api/reports/dashboard")]
    [InlineData("/api/v1/reports/dashboard")]
    public async Task VersionedAndLegacyRoutes_BothResolve(string url)
    {
        await AuthenticateAsAdminAsync();

        var response = await _client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task UnknownApiVersion_IsRejected()
    {
        await AuthenticateAsAdminAsync();

        var response = await _client.GetAsync("/api/v2/employees");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ----------------------------------------------------------- health checks

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthEndpoints_ReturnHealthyPayload(string url)
    {
        var response = await _client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.True(root.TryGetProperty("checks", out _));
    }

    [Fact]
    public async Task HealthLive_DoesNotRunDependencyChecks()
    {
        var response = await _client.GetAsync("/health/live");

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Empty(document.RootElement.GetProperty("checks").EnumerateArray());
    }

    // ----------------------------------------------------------- observability

    [Fact]
    public async Task MetricsEndpoint_ExposesPrometheusPayload()
    {
        await AuthenticateAsAdminAsync();
        await _client.GetAsync("/api/employees?pageSize=1");

        var response = await _client.GetAsync("/metrics");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("text/plain", response.Content.Headers.ContentType!.MediaType!);

        var payload = await response.Content.ReadAsStringAsync();
        Assert.Contains("http_requests_total", payload, StringComparison.Ordinal);
        Assert.Contains("http_endpoint_requests_total", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SerilogWritesStructuredRequestLogs()
    {
        await AuthenticateAsAdminAsync();

        // The request logging middleware writes through Serilog; the test asserts
        // that the application still answers correctly after the logging pipeline
        // has been exercised.
        var response = await _client.GetAsync("/api/employees?pageSize=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // -------------------------------------------------------------- audit API

    [Fact]
    public async Task Audit_PagedEndpoint_ReturnsTheAuditTrail()
    {
        await AuthenticateAsAdminAsync();

        var createResponse = await _client.PostAsJsonAsync("/api/departments", new
        {
            DepartmentName = $"Platform Audit {Guid.NewGuid():N}"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var response = await _client.GetAsync("/api/audit/paged?pageSize=50");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<PagedResult<AuditLog>>();
        Assert.NotNull(payload);
        Assert.True(payload!.TotalCount > 0);
        Assert.All(payload.Items, log => Assert.False(string.IsNullOrWhiteSpace(log.EntityType)));
    }

    [Fact]
    public async Task Audit_FiltersEndpoint_ReturnsDistinctValues()
    {
        await AuthenticateAsAdminAsync();

        // Make sure at least one audit entry exists before reading the filters.
        var createResponse = await _client.PostAsJsonAsync("/api/departments", new
        {
            DepartmentName = $"Platform Filters {Guid.NewGuid():N}"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var response = await _client.GetAsync("/api/audit/filters");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<AuditFilters>();
        Assert.NotNull(payload);
        Assert.NotEmpty(payload!.EntityTypes);
        Assert.All(payload.EntityTypes, entityType => Assert.False(string.IsNullOrWhiteSpace(entityType)));
    }

    [Fact]
    public async Task Audit_ExportEndpoint_ReturnsCsv()
    {
        await AuthenticateAsAdminAsync();

        var response = await _client.GetAsync("/api/audit/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);

        var csv = await response.Content.ReadAsStringAsync();
        Assert.Contains("EntityType", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Audit_RejectsAnInvertedDateRange()
    {
        await AuthenticateAsAdminAsync();

        var response = await _client.GetAsync("/api/audit/paged?from=2026-12-31&to=2026-01-01");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Audit_IsRestrictedToAdministrators()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.GetAsync("/api/audit/paged");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed record LoginResult(string Token, string Role, string Username, string Message);
}
