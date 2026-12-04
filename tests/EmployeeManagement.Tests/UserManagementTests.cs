using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EmployeeManagement.Api.Data;
using EmployeeManagement.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EmployeeManagement.Tests;

/// <summary>
/// Covers self-service registration, account management and password management.
/// </summary>
public class UserManagementTests : IClassFixture<CustomApiFactory>
{
    private readonly CustomApiFactory _factory;
    private readonly HttpClient _client;

    public UserManagementTests(CustomApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = _factory.CreateClient();
        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "admin",
            Password = "Admin123!"
        });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    private async Task<(HttpClient Client, string Token)> CreateUserClientAsync(string username, string password = "Password123!")
    {
        var anonymousClient = _factory.CreateClient();
        var registerResponse = await anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = username,
            Password = password
        });
        registerResponse.EnsureSuccessStatusCode();

        var loginResponse = await anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = username,
            Password = password
        });
        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResult>();

        var userClient = _factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return (userClient, login!.Token);
    }

    [Fact]
    public async Task Registration_CreatesAccountThatCanImmediatelySignIn()
    {
        var anonymousClient = _factory.CreateClient();

        var registerResponse = await anonymousClient.PostAsJsonAsync("/api/auth/register", new
        {
            Username = "self_service_user",
            Password = "Password123!"
        });

        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var loginResponse = await anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "self_service_user",
            Password = "Password123!"
        });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
    }

    [Fact]
    public async Task Registration_WithDuplicateUsername_ReturnsBadRequest()
    {
        var anonymousClient = _factory.CreateClient();
        var payload = new { Username = "duplicate_user", Password = "Password123!" };

        var first = await anonymousClient.PostAsJsonAsync("/api/auth/register", payload);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await anonymousClient.PostAsJsonAsync("/api/auth/register", payload);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WithCorrectCurrentPassword_AllowsLoginWithNewPassword()
    {
        var (userClient, _) = await CreateUserClientAsync("change_password_user");

        var changeResponse = await userClient.PostAsJsonAsync("/api/auth/change-password", new
        {
            CurrentPassword = "Password123!",
            NewPassword = "NewPassword456!"
        });

        Assert.Equal(HttpStatusCode.OK, changeResponse.StatusCode);

        var anonymousClient = _factory.CreateClient();
        var loginResponse = await anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "change_password_user",
            Password = "NewPassword456!"
        });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_ReturnsBadRequest()
    {
        var (userClient, _) = await CreateUserClientAsync("wrong_current_user");

        var response = await userClient.PostAsJsonAsync("/api/auth/change-password", new
        {
            CurrentPassword = "NotThePassword1!",
            NewPassword = "NewPassword456!"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_RequiresAuthentication()
    {
        var anonymousClient = _factory.CreateClient();

        var response = await anonymousClient.PostAsJsonAsync("/api/auth/change-password", new
        {
            CurrentPassword = "Password123!",
            NewPassword = "NewPassword456!"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Users_List_RequiresAdminRole()
    {
        var anonymousClient = _factory.CreateClient();
        var anonymousResponse = await anonymousClient.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        var (userClient, _) = await CreateUserClientAsync("plain_list_user");
        var userResponse = await userClient.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, userResponse.StatusCode);
    }

    [Fact]
    public async Task Users_Admin_CanCreateChangeRoleAndDelete()
    {
        var adminClient = await CreateAdminClientAsync();

        var createResponse = await adminClient.PostAsJsonAsync("/api/users", new
        {
            Username = "managed_user",
            Password = "Password123!",
            Role = "User"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = await createResponse.Content.ReadFromJsonAsync<UserSummary>();
        Assert.NotNull(created);
        Assert.Equal("managed_user", created!.Username);
        Assert.Equal("User", created.Role);

        var roleResponse = await adminClient.PutAsJsonAsync($"/api/users/{created.Id}/role", new
        {
            Role = "Admin"
        });
        Assert.Equal(HttpStatusCode.OK, roleResponse.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await dbContext.Users.SingleAsync(u => u.Id == created.Id);
            Assert.Equal("Admin", stored.Role);
        }

        var deleteResponse = await adminClient.DeleteAsync($"/api/users/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        var listResponse = await adminClient.GetAsync("/api/users");
        var users = await listResponse.Content.ReadFromJsonAsync<UserSummary[]>();
        Assert.DoesNotContain(users!, u => u.Id == created.Id);
    }

    [Fact]
    public async Task Users_Create_WithDuplicateUsername_ReturnsConflict()
    {
        var adminClient = await CreateAdminClientAsync();
        var payload = new { Username = "conflict_user", Password = "Password123!", Role = "User" };

        var first = await adminClient.PostAsJsonAsync("/api/users", payload);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await adminClient.PostAsJsonAsync("/api/users", payload);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Users_Delete_OwnAccount_IsRejected()
    {
        var adminClient = await CreateAdminClientAsync();
        var users = await adminClient.GetFromJsonAsync<UserSummary[]>("/api/users");
        var admin = users!.First(u => u.Username == "admin");

        var response = await adminClient.DeleteAsync($"/api/users/{admin.Id}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Users_ResetPassword_AllowsUserToSignInWithNewPassword()
    {
        var adminClient = await CreateAdminClientAsync();

        var createResponse = await adminClient.PostAsJsonAsync("/api/users", new
        {
            Username = "reset_target",
            Password = "Password123!",
            Role = "User"
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<UserSummary>();

        var resetResponse = await adminClient.PostAsJsonAsync(
            $"/api/users/{created!.Id}/reset-password",
            new { NewPassword = "AdminReset789!" });
        Assert.Equal(HttpStatusCode.OK, resetResponse.StatusCode);

        var anonymousClient = _factory.CreateClient();
        var loginResponse = await anonymousClient.PostAsJsonAsync("/api/auth/login", new
        {
            Username = "reset_target",
            Password = "AdminReset789!"
        });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
    }

    [Fact]
    public async Task Users_ResetPassword_WithWeakPassword_ReturnsBadRequest()
    {
        var adminClient = await CreateAdminClientAsync();
        var users = await adminClient.GetFromJsonAsync<UserSummary[]>("/api/users");
        var target = users!.First(u => u.Username != "admin");

        var response = await adminClient.PostAsJsonAsync(
            $"/api/users/{target.Id}/reset-password",
            new { NewPassword = "weak" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Users_UpdateRole_RejectsUnknownRole()
    {
        var adminClient = await CreateAdminClientAsync();
        var users = await adminClient.GetFromJsonAsync<UserSummary[]>("/api/users");
        var target = users!.First(u => u.Username != "admin");

        var response = await adminClient.PutAsJsonAsync($"/api/users/{target.Id}/role", new
        {
            Role = "SuperAdmin"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed record LoginResult(string Token, string Role, string Username, string Message);
}
