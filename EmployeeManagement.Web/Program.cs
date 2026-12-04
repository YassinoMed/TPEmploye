using EmployeeManagement.Web;
using EmployeeManagement.Web.Auth;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "http://localhost:5280/";

// Authentication services
builder.Services.AddAuthorizationCore();

// Auth service + state provider
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<AuthenticationStateProvider, CustomAuthStateProvider>();
// A DelegatingHandler must never be reused or cached: one instance per
// HttpClient pipeline. A scoped (effectively singleton in Blazor WASM)
// registration makes the factory throw "InnerHandler must be null".
builder.Services.AddTransient<AuthMessageHandler>();
builder.Services.AddScoped<ILocalizationService, LocalizationService>();

// HttpClient with auth header handler for API services
builder.Services.AddHttpClient<IEmployeeService, EmployeeService>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
})
.AddHttpMessageHandler<AuthMessageHandler>();

builder.Services.AddHttpClient<IDepartmentService, DepartmentService>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
})
.AddHttpMessageHandler<AuthMessageHandler>();

builder.Services.AddHttpClient<IReportsService, ReportsService>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
})
.AddHttpMessageHandler<AuthMessageHandler>();

builder.Services.AddHttpClient<IUsersService, UsersService>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
})
.AddHttpMessageHandler<AuthMessageHandler>();

builder.Services.AddHttpClient<IAuditService, AuditService>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
})
.AddHttpMessageHandler<AuthMessageHandler>();

// Standalone HttpClient for AuthService (login/register calls should NOT include the bearer token)
builder.Services.AddHttpClient("api", client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
});

var host = builder.Build();

// Apply the persisted culture before the first render so dates and the
// document language are correct from the start.
var localization = host.Services.GetRequiredService<ILocalizationService>();
await localization.SetCultureAsync(await localization.GetCurrentCultureAsync());

await host.RunAsync();
