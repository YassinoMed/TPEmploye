using EmployeeManagement.Models;
using EmployeeManagement.Web.Models;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace EmployeeManagement.Web.Pages;

public class EmployeeListBase : ComponentBase, IDisposable
{
    private CancellationTokenSource? _searchDebounceCts;
    [Inject]
    public IEmployeeService EmployeeService { get; set; } = default!;

    [Inject]
    public IDepartmentService DepartmentService { get; set; } = default!;

    [Inject]
    public IJSRuntime JS { get; set; } = default!;

    [Inject]
    public ILocalizationService Localizer { get; set; } = default!;

    [Inject]
    public NavigationManager NavigationManager { get; set; } = default!;

    public PagedResult<Employee> PagedEmployees { get; set; } = new();
    public List<Department> Departments { get; set; } = new();
    public bool IsLoading { get; set; } = true;
    public bool IsDeleting { get; set; }
    public bool IsExporting { get; set; }
    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }
    public Employee? EmployeePendingDelete { get; set; }

    public string SearchTerm { get; set; } = string.Empty;
    public string SearchInput { get; set; } = string.Empty;
    public int? SelectedDepartmentId { get; set; }
    public string SortBy { get; set; } = "id";
    public string SortDirection { get; set; } = "asc";
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 10;

    // Localized strings
    public string L_EmployeeList { get; set; } = "Employee List";
    public string L_ManageEmployees { get; set; } = "Manage employees and their department assignments.";
    public string L_AddEmployee { get; set; } = "Add Employee";
    public string L_Search { get; set; } = "Search by name or email...";
    public string L_FilterDepartment { get; set; } = "Filter by department";
    public string L_AllDepartments { get; set; } = "All Departments";
    public string L_ItemsPerPage { get; set; } = "Items per page";
    public string L_EmployeeCount { get; set; } = "employee(s)";
    public string L_NoEmployees { get; set; } = "No employees found";
    public string L_EmptyDirectory { get; set; } = "The employee directory is currently empty.";
    public string L_AddFirstEmployee { get; set; } = "Add First Employee";
    public string L_Loading { get; set; } = "Loading employees...";
    public string L_View { get; set; } = "View";
    public string L_Edit { get; set; } = "Edit";
    public string L_Delete { get; set; } = "Delete";
    public string L_ExportCsv { get; set; } = "Export CSV";
    public string L_ExportExcel { get; set; } = "Export Excel";
    public string L_ExportPdf { get; set; } = "Export PDF";
    public string L_ConfirmDeletion { get; set; } = "Confirm Deletion";
    public string L_AreYouSure { get; set; } = "Are you sure you want to delete";
    public string L_Cancel { get; set; } = "Cancel";
    public string L_ConfirmDelete { get; set; } = "Confirm Delete";
    public string L_Deleting { get; set; } = "Deleting...";
    public string L_Email { get; set; } = "Email";
    public string L_Gender { get; set; } = "Gender";
    public string L_BirthDate { get; set; } = "Birth Date";
    public string L_Previous { get; set; } = "Previous";
    public string L_Next { get; set; } = "Next";
    public string L_Retry { get; set; } = "Retry";
    public string L_Close { get; set; } = "Close";
    public string L_SortBy { get; set; } = "Sort by";
    public string L_SortId { get; set; } = "ID (ascending)";
    public string L_SortNameAsc { get; set; } = "Name A-Z";
    public string L_SortNameDesc { get; set; } = "Name Z-A";
    public string L_SortEmail { get; set; } = "Email A-Z";
    public string L_SortBirthDateDesc { get; set; } = "Birth date (newest)";
    public string L_SortDepartment { get; set; } = "Department A-Z";
    public string L_MoveToTrash { get; set; } = "Move to trash";
    public string L_MoveToTrashConfirmation { get; set; } = "Move to trash";
    public string L_EmployeeMovedToTrash { get; set; } = "Employee {0} {1} was moved to the trash.";
    public string L_TrashHint { get; set; } = "The record stays in the trash and can be restored by an administrator.";

    protected override async Task OnInitializedAsync()
    {
        await LoadLocalizedStringsAsync();
        await ReadStatusFromQueryAsync();
        await LoadDataAsync();
    }

    protected async Task LoadLocalizedStringsAsync()
    {
        L_EmployeeList = await Localizer.GetString("Employee List - PageTitle");
        L_ManageEmployees = await Localizer.GetString("Manage employees and their department assignments.");
        L_AddEmployee = await Localizer.GetString("Add Employee");
        L_Search = await Localizer.GetString("Search by name or email...");
        L_FilterDepartment = await Localizer.GetString("Filter by department");
        L_AllDepartments = await Localizer.GetString("All Departments");
        L_ItemsPerPage = await Localizer.GetString("Items per page");
        L_EmployeeCount = await Localizer.GetString("employee(s)");
        L_NoEmployees = await Localizer.GetString("No employees found");
        L_EmptyDirectory = await Localizer.GetString("The employee directory is currently empty.");
        L_AddFirstEmployee = await Localizer.GetString("Add First Employee");
        L_Loading = await Localizer.GetString("Loading employees...");
        L_View = await Localizer.GetString("View");
        L_Edit = await Localizer.GetString("Edit");
        L_Delete = await Localizer.GetString("Delete");
        L_ExportCsv = await Localizer.GetString("Export CSV");
        L_ExportExcel = await Localizer.GetString("Export Excel");
        L_ExportPdf = await Localizer.GetString("Export PDF");
        L_ConfirmDeletion = await Localizer.GetString("Confirm Deletion");
        L_AreYouSure = await Localizer.GetString("Are you sure you want to delete");
        L_Cancel = await Localizer.GetString("Cancel");
        L_ConfirmDelete = await Localizer.GetString("Confirm Delete");
        L_Deleting = await Localizer.GetString("Deleting...");
        L_Email = await Localizer.GetString("Email");
        L_Gender = await Localizer.GetString("Gender");
        L_BirthDate = await Localizer.GetString("Birth Date");
        L_Previous = await Localizer.GetString("Previous");
        L_Next = await Localizer.GetString("Next");
        L_Retry = await Localizer.GetString("Retry");
        L_Close = await Localizer.GetString("Close");
        L_SortBy = await Localizer.GetString("Sort by");
        L_SortId = await Localizer.GetString("ID (ascending)");
        L_SortNameAsc = await Localizer.GetString("Name A-Z");
        L_SortNameDesc = await Localizer.GetString("Name Z-A");
        L_SortEmail = await Localizer.GetString("Email A-Z");
        L_SortBirthDateDesc = await Localizer.GetString("Birth date (newest)");
        L_SortDepartment = await Localizer.GetString("Department A-Z");
        L_MoveToTrash = await Localizer.GetString("Move to trash");
        L_MoveToTrashConfirmation = await Localizer.GetString("Move to trash");
        L_EmployeeMovedToTrash = await Localizer.GetString("Employee {0} {1} was moved to the trash.");
        L_TrashHint = await Localizer.GetString("The record stays in the trash and can be restored by an administrator.");
    }

    protected async Task LoadDataAsync()
    {
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var departmentsTask = DepartmentService.GetDepartments();
            var employeesTask = EmployeeService.GetEmployees(new EmployeeQueryParameters
            {
                SearchTerm = string.IsNullOrWhiteSpace(SearchTerm) ? null : SearchTerm,
                DepartmentId = SelectedDepartmentId,
                SortBy = SortBy,
                SortDirection = SortDirection,
                PageNumber = PageNumber,
                PageSize = PageSize
            });

            await Task.WhenAll(departmentsTask, employeesTask);

            Departments = departmentsTask.Result.ToList();
            PagedEmployees = employeesTask.Result;

            // If current page is beyond available pages after deletion, go back one page.
            if (PagedEmployees.TotalPages > 0 && PageNumber > PagedEmployees.TotalPages)
            {
                PageNumber = PagedEmployees.TotalPages;
                await LoadDataAsync();
                return;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Failed to load employees: {0}", ex.Message);
            PagedEmployees = new PagedResult<Employee>();
            Departments = new List<Department>();
        }
        finally
        {
            IsLoading = false;
        }
    }

    protected async Task OnSearchChanged()
    {
        PageNumber = 1;
        await LoadDataAsync();
    }

    protected async Task OnSearchInput(ChangeEventArgs e)
    {
        SearchInput = e.Value?.ToString() ?? string.Empty;

        // Debounce typing so the API is not called on every keystroke.
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchDebounceCts = cts;

        try
        {
            await Task.Delay(400, cts.Token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        if (cts.IsCancellationRequested)
        {
            return;
        }

        SearchTerm = SearchInput;
        PageNumber = 1;
        await LoadDataAsync();
    }

    protected async Task OnSortChanged(ChangeEventArgs e)
    {
        var value = e.Value?.ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var parts = value.Split(':', 2);
        SortBy = parts[0];
        SortDirection = parts.Length > 1 ? parts[1] : "asc";
        PageNumber = 1;
        await LoadDataAsync();
    }

    protected async Task OnDepartmentChanged(ChangeEventArgs e)
    {
        var value = e.Value?.ToString();
        SelectedDepartmentId = string.IsNullOrWhiteSpace(value)
            ? null
            : int.Parse(value!);
        PageNumber = 1;
        await LoadDataAsync();
    }

    protected async Task OnPageChanged(int pageNumber)
    {
        PageNumber = pageNumber;
        await LoadDataAsync();
    }

    protected async Task OnPageSizeChanged(ChangeEventArgs e)
    {
        if (int.TryParse(e.Value?.ToString(), out var size) && size > 0)
        {
            PageSize = size;
            PageNumber = 1;
            await LoadDataAsync();
        }
    }

    protected async Task ExportEmployeesAsync(string format)
    {
        if (IsExporting)
        {
            return;
        }

        IsExporting = true;
        ErrorMessage = null;

        try
        {
            var bytes = await EmployeeService.ExportEmployeesAsync(
                string.IsNullOrWhiteSpace(SearchTerm) ? null : SearchTerm,
                SelectedDepartmentId,
                SortBy,
                SortDirection,
                format);

            var extension = ExportFormats.GetExtension(format);
            var fileName = $"employees_{DateTime.UtcNow:yyyyMMdd_HHmmss}.{extension}";
            await JS.InvokeVoidAsync(
                "downloadFile",
                fileName,
                ExportFormats.GetContentType(format),
                Convert.ToBase64String(bytes));

            SuccessMessage = await Localizer.GetString("Employees exported successfully.");
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Export failed: {0}", ex.Message);
        }
        finally
        {
            IsExporting = false;
        }
    }

    protected void RequestDelete(Employee employee)
    {
        EmployeePendingDelete = employee;
    }

    protected void CancelDelete()
    {
        if (!IsDeleting)
        {
            EmployeePendingDelete = null;
        }
    }

    protected async Task ConfirmDeleteAsync()
    {
        if (EmployeePendingDelete == null || IsDeleting)
        {
            return;
        }

        IsDeleting = true;
        ErrorMessage = null;
        var target = EmployeePendingDelete;

        try
        {
            await EmployeeService.DeleteEmployee(target.EmployeeId);
            SuccessMessage = await Localizer.GetString(
                "Employee {0} {1} was moved to the trash.",
                target.FirstName,
                target.LastName);
            EmployeePendingDelete = null;

            // Reload data; if we deleted the last item on a page, go back one page.
            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Failed to delete employee: {0}", ex.Message);
        }
        finally
        {
            IsDeleting = false;
        }
    }

    protected void ClearMessages()
    {
        SuccessMessage = null;
        ErrorMessage = null;
    }

    private async Task ReadStatusFromQueryAsync()
    {
        var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
        if (string.IsNullOrWhiteSpace(uri.Query))
        {
            return;
        }

        var query = uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries);

        foreach (var pair in query)
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && kv[0] == "saved")
            {
                SuccessMessage = kv[1] == "created"
                    ? await Localizer.GetString("Employee created successfully.")
                    : await Localizer.GetString("Employee updated successfully.");
            }
        }
    }

    public void Dispose()
    {
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
    }
}
