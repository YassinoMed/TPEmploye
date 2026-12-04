using Bunit;
using EmployeeManagement.Web.Auth;
using EmployeeManagement.Web.Pages;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EmployeeManagement.Tests;

/// <summary>
/// Component level tests (bUnit) covering the pages that were previously only
/// exercised through the end-to-end suite: authentication, user administration,
/// departments, reports and the audit trail.
/// </summary>
public class BlazorPageTests : TestContext
{
    private readonly FakeAuthService _authService = new();

    public BlazorPageTests()
    {
        Services.AddSingleton<ILocalizationService>(new TestLocalizationService());
        Services.AddSingleton<IAuthService>(_authService);
        Services.AddSingleton<AuthenticationStateProvider>(
            new CustomAuthStateProvider(_authService));
        Services.AddSingleton<IConfiguration>(BuildConfiguration());
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static IConfiguration BuildConfiguration(params (string Key, string? Value)[] values)
    {
        var data = new Dictionary<string, string?>
        {
            ["DemoCredentials:Enabled"] = "false",
            ["DemoCredentials:Username"] = string.Empty,
            ["DemoCredentials:Password"] = string.Empty
        };

        foreach (var (key, value) in values)
        {
            data[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(data).Build();
    }

    // ---------------------------------------------------------------- Login

    [Fact]
    public void Login_RedirectsToTheEmployeeList_WhenTheCredentialsAreAccepted()
    {
        _authService.LoginOutcome = new EmployeeManagement.Web.Models.LoginResult { Success = true };

        var cut = RenderComponent<Login>();

        cut.Find("#username").Change("admin");
        cut.Find("#password").Change("Admin123!");
        cut.Find("form").Submit();

        Assert.Equal("admin", _authService.LastLoginUsername);
        Assert.Equal("Admin123!", _authService.LastLoginPassword);

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/EmployeeList", navigation.Uri);
    }

    [Fact]
    public void Login_ShowsTheErrorAndStaysOnThePage_WhenTheCredentialsAreRejected()
    {
        _authService.LoginOutcome = new EmployeeManagement.Web.Models.LoginResult
        {
            Success = false,
            Error = "Invalid username or password."
        };

        var cut = RenderComponent<Login>();

        cut.Find("#username").Change("admin");
        cut.Find("#password").Change("wrong");
        cut.Find("form").Submit();

        Assert.Contains("Invalid username or password.", cut.Markup);

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.DoesNotContain("EmployeeList", navigation.Uri);
    }

    [Fact]
    public void Login_OffersTheResendLink_WhenTheEmailAddressIsNotVerified()
    {
        _authService.LoginOutcome = new EmployeeManagement.Web.Models.LoginResult
        {
            Success = false,
            EmailNotVerified = true
        };

        var cut = RenderComponent<Login>();

        cut.Find("#username").Change("newcomer");
        cut.Find("#password").Change("Passw0rd!");
        cut.Find("form").Submit();

        Assert.Contains("not verified", cut.Markup);
        Assert.Contains("verify-email", cut.Markup);
    }

    [Fact]
    public void Login_HidesTheDemonstrationCredentials_ByDefault()
    {
        var cut = RenderComponent<Login>();

        Assert.DoesNotContain("Demo account", cut.Markup);
    }

    [Fact]
    public void Login_ShowsTheDemonstrationCredentials_WhenTheyAreExplicitlyEnabled()
    {
        Services.AddSingleton<IConfiguration>(BuildConfiguration(
            ("DemoCredentials:Enabled", "true"),
            ("DemoCredentials:Username", "demo"),
            ("DemoCredentials:Password", "Demo123!")));

        var cut = RenderComponent<Login>();

        Assert.Contains("Demo account", cut.Markup);
        Assert.Contains("demo", cut.Markup);
        Assert.Contains("Demo123!", cut.Markup);
    }

    // ------------------------------------------------------------- Register

    [Fact]
    public void Register_BlocksTheSubmission_WhenTheMandatoryFieldsAreEmpty()
    {
        var cut = RenderComponent<Register>();

        cut.Find("form").Submit();

        Assert.Contains("Username is required.", cut.Markup);
        Assert.Contains("Email is required.", cut.Markup);
        Assert.Contains("Password is required.", cut.Markup);
        Assert.Null(_authService.LastRegistrationUsername);
    }

    [Fact]
    public void Register_AsksTheUserToVerifyTheEmailAddress_WhenVerificationIsRequired()
    {
        _authService.RegistrationOutcome = new EmployeeManagement.Web.Models.RegistrationResult
        {
            Success = true,
            EmailVerificationRequired = true
        };

        var cut = RenderComponent<Register>();

        cut.Find("#registerUsername").Change("newcomer");
        cut.Find("#registerEmail").Change("newcomer@company.com");
        cut.Find("#registerPassword").Change("Passw0rd!");
        cut.Find("#registerConfirmPassword").Change("Passw0rd!");
        cut.Find("form").Submit();

        Assert.Equal("newcomer", _authService.LastRegistrationUsername);
        Assert.Equal("newcomer@company.com", _authService.LastRegistrationEmail);
        Assert.Contains("Check your inbox", cut.Markup);
    }

    [Fact]
    public void Register_RedirectsToTheLoginPage_WhenNoVerificationIsRequired()
    {
        _authService.RegistrationOutcome = new EmployeeManagement.Web.Models.RegistrationResult
        {
            Success = true,
            EmailVerificationRequired = false
        };

        var cut = RenderComponent<Register>();

        cut.Find("#registerUsername").Change("newcomer");
        cut.Find("#registerEmail").Change("newcomer@company.com");
        cut.Find("#registerPassword").Change("Passw0rd!");
        cut.Find("#registerConfirmPassword").Change("Passw0rd!");
        cut.Find("form").Submit();

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/login?registered=1", navigation.Uri);
    }

    [Fact]
    public void Register_ShowsTheServerError_WhenTheAccountCannotBeCreated()
    {
        _authService.RegistrationOutcome = new EmployeeManagement.Web.Models.RegistrationResult
        {
            Success = false,
            Error = "Username already exists."
        };

        var cut = RenderComponent<Register>();

        cut.Find("#registerUsername").Change("admin");
        cut.Find("#registerEmail").Change("admin@company.com");
        cut.Find("#registerPassword").Change("Passw0rd!");
        cut.Find("#registerConfirmPassword").Change("Passw0rd!");
        cut.Find("form").Submit();

        Assert.Contains("Username already exists.", cut.Markup);
    }

    // -------------------------------------------------------- ChangePassword

    [Fact]
    public void ChangePassword_ConfirmsTheChange_AndClearsTheFields()
    {
        var cut = RenderComponent<ChangePassword>();

        cut.Find("#currentPassword").Change("Old12345!");
        cut.Find("#newPassword").Change("New12345!");
        cut.Find("#confirmNewPassword").Change("New12345!");
        cut.Find("form").Submit();

        Assert.Equal("Old12345!", _authService.LastCurrentPassword);
        Assert.Equal("New12345!", _authService.LastNewPassword);
        Assert.Contains("Your password was changed successfully.", cut.Markup);
        Assert.Equal(string.Empty, cut.Find("#currentPassword").GetAttribute("value"));
    }

    [Fact]
    public void ChangePassword_ShowsTheServerError_WhenTheChangeIsRejected()
    {
        _authService.ChangePasswordOutcome = (false, "The current password is incorrect.");

        var cut = RenderComponent<ChangePassword>();

        cut.Find("#currentPassword").Change("Old12345!");
        cut.Find("#newPassword").Change("New12345!");
        cut.Find("#confirmNewPassword").Change("New12345!");
        cut.Find("form").Submit();

        Assert.Contains("The current password is incorrect.", cut.Markup);
        Assert.DoesNotContain("Your password was changed successfully.", cut.Markup);
    }

    [Fact]
    public void ChangePassword_BlocksTheSubmission_WhenTheFieldsAreEmpty()
    {
        var cut = RenderComponent<ChangePassword>();

        cut.Find("form").Submit();

        Assert.Contains("Current password is required.", cut.Markup);
        Assert.Contains("New password is required.", cut.Markup);
        Assert.Null(_authService.LastCurrentPassword);
    }

    // -------------------------------------------------------------- UserList

    [Fact]
    public void UserList_RendersTheUsers_AndFiltersThemByTheSearchTerm()
    {
        Services.AddSingleton<IUsersService>(new FakeUsersService());

        var cut = RenderComponent<UserList>();

        Assert.Contains("jane", cut.Markup);
        Assert.Contains("bob", cut.Markup);

        cut.Find("#userSearch").Input("ja");

        Assert.Contains("jane", cut.Markup);
        Assert.DoesNotContain("bob", cut.Markup);
    }

    [Fact]
    public void UserList_CreatesAUser_AndConfirmsTheOperation()
    {
        var usersService = new FakeUsersService();
        Services.AddSingleton<IUsersService>(usersService);

        var cut = RenderComponent<UserList>();

        cut.Find("button.btn-primary").Click();
        cut.Find("#newUsername").Change("carol");
        cut.Find("#newPassword").Change("Passw0rd!");
        cut.Find("form").Submit();

        Assert.Equal("carol", usersService.LastCreatedUsername);
        Assert.Equal("Passw0rd!", usersService.LastCreatedPassword);
        Assert.Equal("User", usersService.LastCreatedRole);
        Assert.Contains("was created", cut.Markup);
        Assert.Contains("carol", cut.Markup);
    }

    [Fact]
    public void UserList_ChangesTheRoleOfAUser()
    {
        var usersService = new FakeUsersService();
        Services.AddSingleton<IUsersService>(usersService);

        var cut = RenderComponent<UserList>();

        cut.Find("#role-2").Change("Admin");

        Assert.Equal(2, usersService.LastRoleUserId);
        Assert.Equal("Admin", usersService.LastRole);
        Assert.Contains("Role updated for", cut.Markup);
    }

    [Fact]
    public void UserList_ResetsThePassword_AfterBothFieldsMatch()
    {
        var usersService = new FakeUsersService();
        Services.AddSingleton<IUsersService>(usersService);

        var cut = RenderComponent<UserList>();

        cut.Find("[aria-label='Reset password jane']").Click();
        cut.Find("#reset-2").Input("N3wPassword!");
        cut.Find("#reset-confirm-2").Input("N3wPassword!");
        cut.FindAll("button.btn-primary.btn-sm")[0].Click();

        Assert.Equal(2, usersService.LastResetUserId);
        Assert.Equal("N3wPassword!", usersService.LastResetPassword);
        Assert.Contains("Password reset for", cut.Markup);
    }

    [Fact]
    public void UserList_RefusesTheReset_WhenThePasswordsDoNotMatch()
    {
        var usersService = new FakeUsersService();
        Services.AddSingleton<IUsersService>(usersService);

        var cut = RenderComponent<UserList>();

        cut.Find("[aria-label='Reset password jane']").Click();
        cut.Find("#reset-2").Input("N3wPassword!");
        cut.Find("#reset-confirm-2").Input("Different123!");
        cut.FindAll("button.btn-primary.btn-sm")[0].Click();

        Assert.Null(usersService.LastResetUserId);
        Assert.Contains("The passwords do not match.", cut.Markup);
    }

    [Fact]
    public void UserList_DeletesAUser_OnlyAfterTheConfirmationDialog()
    {
        var usersService = new FakeUsersService();
        Services.AddSingleton<IUsersService>(usersService);

        var cut = RenderComponent<UserList>();

        cut.Find("[aria-label='Delete jane']").Click();
        Assert.Contains("Confirm Deletion", cut.Markup);
        Assert.Null(usersService.LastDeletedUserId);

        cut.Find("[role='dialog'] button.btn-danger").Click();

        Assert.Equal(2, usersService.LastDeletedUserId);
        Assert.Contains("was deleted", cut.Markup);

        // The removed account disappears from the table (the confirmation
        // message still mentions its name).
        var rows = cut.FindAll("tbody tr th");
        Assert.DoesNotContain(rows, row => row.TextContent.Contains("jane", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void UserList_ProtectsTheCurrentAccount_FromDeletionAndRoleChange()
    {
        Services.AddSingleton<IUsersService>(new FakeUsersService());

        var cut = RenderComponent<UserList>();

        var deleteButton = cut.Find("[aria-label='Delete admin']");
        Assert.True(deleteButton.HasAttribute("disabled"));

        var roleSelect = cut.Find("#role-1");
        Assert.True(roleSelect.HasAttribute("disabled"));
    }

    // --------------------------------------------------------- DepartmentList

    [Fact]
    public void DepartmentList_RendersTheDepartments_AndFiltersThemByTheSearchTerm()
    {
        Services.AddSingleton<IDepartmentService>(new FakeDepartmentService());

        var cut = RenderComponent<DepartmentList>();

        Assert.Contains("IT", cut.Markup);
        Assert.Contains("Finance", cut.Markup);

        cut.Find("input.form-control").Input("hr");

        Assert.Contains("HR", cut.Markup);
        Assert.DoesNotContain("Finance", cut.Markup);
    }

    [Fact]
    public void DepartmentList_DeletesADepartment_OnlyAfterTheConfirmationDialog()
    {
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<DepartmentList>();

        cut.Find("[aria-label='Delete IT']").Click();
        Assert.Contains("Confirm Deletion", cut.Markup);
        Assert.Equal(3, departmentService.Departments.Count);

        cut.Find("[role='dialog'] button.btn-danger").Click();

        Assert.Equal(2, departmentService.Departments.Count);
        Assert.Contains("was deleted", cut.Markup);
    }

    [Fact]
    public void DepartmentList_ExportsTheDepartmentsThroughTheBrowserDownload()
    {
        Services.AddSingleton<IDepartmentService>(new FakeDepartmentService());

        var cut = RenderComponent<DepartmentList>();

        cut.Find("button.btn-outline-success").Click();

        Assert.Contains("exported successfully", cut.Markup);
        var invocations = JSInterop.Invocations["downloadFile"];
        Assert.NotEmpty(invocations);
    }

    // ------------------------------------------------------- DepartmentDetails

    [Fact]
    public void DepartmentDetails_RendersTheMembersOfTheDepartment()
    {
        Services.AddSingleton<IDepartmentService>(new FakeDepartmentService());
        Services.AddSingleton<IEmployeeService>(new FakeEmployeeService());

        var cut = RenderComponent<DepartmentDetails>(p => p.Add(x => x.Id, 1));

        Assert.Contains("IT", cut.Markup);
        Assert.Contains("John Hastings", cut.Markup);
        Assert.Contains("john.hastings@company.com", cut.Markup);
    }

    [Fact]
    public void DepartmentDetails_ShowsAnError_WhenTheDepartmentDoesNotExist()
    {
        Services.AddSingleton<IDepartmentService>(new FakeDepartmentService());
        Services.AddSingleton<IEmployeeService>(new FakeEmployeeService());

        var cut = RenderComponent<DepartmentDetails>(p => p.Add(x => x.Id, 999));

        Assert.Contains("was not found", cut.Markup);
    }

    // ---------------------------------------------------------- EditDepartment

    [Fact]
    public void EditDepartment_CreatesADepartment_InCreateMode()
    {
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<EditDepartment>();

        cut.Find("#departmentName").Change("Legal");
        cut.Find("form").Submit();

        Assert.Contains(departmentService.Departments, d => d.DepartmentName == "Legal");

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/DepartmentList?saved=created", navigation.Uri);
    }

    [Fact]
    public void EditDepartment_UpdatesADepartment_InEditMode()
    {
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<EditDepartment>(p => p.Add(x => x.Id, "1"));

        Assert.Contains("IT", cut.Markup);

        cut.Find("#departmentName").Change("Research");
        cut.Find("form").Submit();

        Assert.Contains(departmentService.Departments, d => d.DepartmentName == "Research");

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/DepartmentList?saved=updated", navigation.Uri);
    }

    [Fact]
    public void EditDepartment_ShowsAnError_WhenTheIdentifierIsInvalid()
    {
        Services.AddSingleton<IDepartmentService>(new FakeDepartmentService());

        var cut = RenderComponent<EditDepartment>(p => p.Add(x => x.Id, "abc"));

        Assert.Contains("Invalid department ID", cut.Markup);
    }

    [Fact]
    public void EditDepartment_BlocksTheSubmission_WhenTheNameIsTooShort()
    {
        var departmentService = new FakeDepartmentService();
        Services.AddSingleton<IDepartmentService>(departmentService);

        var cut = RenderComponent<EditDepartment>();

        cut.Find("#departmentName").Change("A");
        cut.Find("form").Submit();

        Assert.Contains("Department name must be between 2 and 100 characters.", cut.Markup);
        Assert.DoesNotContain(departmentService.Departments, d => d.DepartmentName == "A");
    }

    // ----------------------------------------------------------------- Reports

    [Fact]
    public void Reports_RendersTheDashboardStatisticsAndTheBreakdowns()
    {
        Services.AddSingleton<IReportsService>(new FakeReportsService());

        var cut = RenderComponent<Reports>();

        Assert.Contains("42", cut.Markup);
        Assert.Contains("IT", cut.Markup);
        Assert.Contains("HR", cut.Markup);
        Assert.Contains("Male", cut.Markup);
        Assert.Contains("Female", cut.Markup);
    }

    [Fact]
    public void Reports_ExportsTheDashboardThroughTheBrowserDownload()
    {
        var reportsService = new FakeReportsService();
        Services.AddSingleton<IReportsService>(reportsService);

        var cut = RenderComponent<Reports>();

        cut.Find("button.btn-outline-success").Click();

        Assert.Equal("csv", reportsService.LastExportFormat);
        Assert.NotEmpty(JSInterop.Invocations["downloadFile"]);
    }

    [Fact]
    public void Reports_RejectsAnInvertedDateRange()
    {
        var reportsService = new FakeReportsService();
        Services.AddSingleton<IReportsService>(reportsService);

        var cut = RenderComponent<Reports>();

        cut.Find("#reportFrom").Change("2026-02-01");
        cut.Find("#reportTo").Change("2026-01-01");
        cut.Find("button.btn-primary").Click();

        Assert.Contains("The start date must be before or equal to the end date.", cut.Markup);
        Assert.Null(reportsService.LastFrom);
    }

    [Fact]
    public void Reports_ForwardsTheDateRangeToTheService()
    {
        var reportsService = new FakeReportsService();
        Services.AddSingleton<IReportsService>(reportsService);

        var cut = RenderComponent<Reports>();

        cut.Find("#reportFrom").Change("2026-01-01");
        cut.Find("#reportTo").Change("2026-01-31");
        cut.Find("button.btn-primary").Click();

        Assert.Equal(new DateTime(2026, 1, 1), reportsService.LastFrom);
        Assert.Equal(new DateTime(2026, 1, 31), reportsService.LastTo);
    }

    // ------------------------------------------------------------------- Audit

    [Fact]
    public void Audit_RendersTheAuditTrail()
    {
        Services.AddSingleton<IAuditService>(new FakeAuditService());

        var cut = RenderComponent<Audit>();

        Assert.Contains("John Hastings", cut.Markup);
        Assert.Contains("Created", cut.Markup);
        Assert.Contains("Showing 1 to 3 of 3", cut.Markup);
    }

    [Fact]
    public void Audit_FiltersTheTrailByEntityType()
    {
        var auditService = new FakeAuditService();
        Services.AddSingleton<IAuditService>(auditService);

        var cut = RenderComponent<Audit>();

        cut.Find("#auditEntityType").Change("Employee");
        cut.Find("button.btn-primary").Click();

        Assert.Equal("Employee", auditService.LastQuery?.EntityType);
        Assert.Contains("John Hastings", cut.Markup);
        Assert.DoesNotContain("HR", cut.Markup);
    }

    [Fact]
    public void Audit_ShowsTheEmptyState_WhenNoEntryMatches()
    {
        Services.AddSingleton<IAuditService>(new FakeAuditService());

        var cut = RenderComponent<Audit>();

        cut.Find("#auditUser").Change("nobody");
        cut.Find("button.btn-primary").Click();

        Assert.Contains("No audit entries found.", cut.Markup);
    }

    [Fact]
    public void Audit_ExportsTheTrailThroughTheBrowserDownload()
    {
        var auditService = new FakeAuditService();
        Services.AddSingleton<IAuditService>(auditService);

        var cut = RenderComponent<Audit>();

        cut.Find("button.btn-outline-success").Click();

        Assert.Equal(200, auditService.LastQuery?.PageSize);
        Assert.Contains("exported successfully", cut.Markup);
        Assert.NotEmpty(JSInterop.Invocations["downloadFile"]);
    }

    [Fact]
    public void Audit_ShowsTheError_WhenTheServiceFails()
    {
        var auditService = new FakeAuditService { ThrowOnLoad = true };
        Services.AddSingleton<IAuditService>(auditService);

        var cut = RenderComponent<Audit>();

        Assert.Contains("Failed to load audit logs", cut.Markup);
    }
}
