using EmployeeManagement.Models;
using EmployeeManagement.Web.Models;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace EmployeeManagement.Web.Pages;

public class DepartmentListBase : ComponentBase
{
    [Inject]
    public IDepartmentService DepartmentService { get; set; } = default!;

    [Inject]
    public NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    public ILocalizationService Localizer { get; set; } = default!;

    [Inject]
    public IJSRuntime JS { get; set; } = default!;

    public List<Department> Departments { get; set; } = new();
    public bool IsLoading { get; set; } = true;
    public bool IsDeleting { get; set; }
    public bool IsExporting { get; set; }
    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }
    public Department? DepartmentPendingDelete { get; set; }

    public string SearchTerm { get; set; } = string.Empty;
    public string SortBy { get; set; } = "name";
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 12;

    public IEnumerable<Department> FilteredDepartments
    {
        get
        {
            var query = Departments.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(SearchTerm))
            {
                var term = SearchTerm.Trim();
                query = query.Where(d => d.DepartmentName.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            query = SortBy switch
            {
                "name_desc" => query.OrderByDescending(d => d.DepartmentName),
                "count" => query.OrderBy(d => d.EmployeeCount).ThenBy(d => d.DepartmentName),
                "count_desc" => query.OrderByDescending(d => d.EmployeeCount).ThenBy(d => d.DepartmentName),
                _ => query.OrderBy(d => d.DepartmentName)
            };

            return query;
        }
    }

    public int TotalCount => FilteredDepartments.Count();

    public int TotalPages => PageSize > 0
        ? (int)Math.Ceiling((double)TotalCount / PageSize)
        : 0;

    public List<Department> PagedDepartments => FilteredDepartments
        .Skip((PageNumber - 1) * PageSize)
        .Take(PageSize)
        .ToList();

    // Localized strings
    public string L_DepartmentList { get; set; } = "Department List";
    public string L_ManageDepartments { get; set; } = "Manage organizational departments.";
    public string L_AddDepartment { get; set; } = "Add Department";
    public string L_AddFirstDepartment { get; set; } = "Add First Department";
    public string L_Loading { get; set; } = "Loading departments...";
    public string L_NoDepartments { get; set; } = "No departments found";
    public string L_EmptyDirectory { get; set; } = "The department directory is currently empty.";
    public string L_Department { get; set; } = "Department";
    public string L_Edit { get; set; } = "Edit";
    public string L_Delete { get; set; } = "Delete";
    public string L_View { get; set; } = "View";
    public string L_Retry { get; set; } = "Retry";
    public string L_ConfirmDeletion { get; set; } = "Confirm Deletion";
    public string L_AreYouSure { get; set; } = "Are you sure you want to delete";
    public string L_Cancel { get; set; } = "Cancel";
    public string L_ConfirmDelete { get; set; } = "Confirm Delete";
    public string L_Deleting { get; set; } = "Deleting...";
    public string L_Search { get; set; } = "Search departments...";
    public string L_SortBy { get; set; } = "Sort by";
    public string L_SortNameAsc { get; set; } = "Name A-Z";
    public string L_SortNameDesc { get; set; } = "Name Z-A";
    public string L_SortCountAsc { get; set; } = "Headcount (low to high)";
    public string L_SortCountDesc { get; set; } = "Headcount (high to low)";
    public string L_Employees { get; set; } = "employee(s)";
    public string L_ExportCsv { get; set; } = "Export CSV";
    public string L_ExportExcel { get; set; } = "Export Excel";
    public string L_ExportPdf { get; set; } = "Export PDF";
    public string L_Previous { get; set; } = "Previous";
    public string L_Next { get; set; } = "Next";
    public string L_ItemsPerPage { get; set; } = "Items per page";

    protected override async Task OnInitializedAsync()
    {
        await LoadLocalizedStringsAsync();
        await ReadStatusFromQueryAsync();
        await LoadDepartmentsAsync();
    }

    protected async Task LoadLocalizedStringsAsync()
    {
        var strings = await Localizer.GetStrings(
            "Department List - PageTitle", "Manage organizational departments.", "Add Department",
            "Add First Department", "Loading departments...", "No departments found",
            "The department directory is currently empty.", "Department", "Edit", "Delete", "View", "Retry",
            "Confirm Deletion", "Are you sure you want to delete", "Cancel", "Confirm Delete", "Deleting...",
            "Search departments...", "Sort by", "Name A-Z", "Name Z-A",
            "Headcount (low to high)", "Headcount (high to low)", "employee(s)", "Export CSV",
            "Export Excel", "Export PDF",
            "Previous", "Next", "Items per page");

        L_DepartmentList = strings["Department List - PageTitle"];
        L_ManageDepartments = strings["Manage organizational departments."];
        L_AddDepartment = strings["Add Department"];
        L_AddFirstDepartment = strings["Add First Department"];
        L_Loading = strings["Loading departments..."];
        L_NoDepartments = strings["No departments found"];
        L_EmptyDirectory = strings["The department directory is currently empty."];
        L_Department = strings["Department"];
        L_Edit = strings["Edit"];
        L_Delete = strings["Delete"];
        L_View = strings["View"];
        L_Retry = strings["Retry"];
        L_ConfirmDeletion = strings["Confirm Deletion"];
        L_AreYouSure = strings["Are you sure you want to delete"];
        L_Cancel = strings["Cancel"];
        L_ConfirmDelete = strings["Confirm Delete"];
        L_Deleting = strings["Deleting..."];
        L_Search = strings["Search departments..."];
        L_SortBy = strings["Sort by"];
        L_SortNameAsc = strings["Name A-Z"];
        L_SortNameDesc = strings["Name Z-A"];
        L_SortCountAsc = strings["Headcount (low to high)"];
        L_SortCountDesc = strings["Headcount (high to low)"];
        L_Employees = strings["employee(s)"];
        L_ExportCsv = strings["Export CSV"];
        L_ExportExcel = strings["Export Excel"];
        L_ExportPdf = strings["Export PDF"];
        L_Previous = strings["Previous"];
        L_Next = strings["Next"];
        L_ItemsPerPage = strings["Items per page"];
    }

    protected async Task LoadDepartmentsAsync()
    {
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var result = await DepartmentService.GetDepartments();
            Departments = result.ToList();

            // Keep the current page valid after reloads.
            if (TotalPages > 0 && PageNumber > TotalPages)
            {
                PageNumber = TotalPages;
            }
            else if (PageNumber < 1)
            {
                PageNumber = 1;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Failed to load departments: {0}", ex.Message);
            Departments = new List<Department>();
        }
        finally
        {
            IsLoading = false;
        }
    }

    protected void OnSearchInput(ChangeEventArgs e)
    {
        SearchTerm = e.Value?.ToString() ?? string.Empty;
        PageNumber = 1;
    }

    protected void OnSortChanged(ChangeEventArgs e)
    {
        SortBy = e.Value?.ToString() ?? "name";
        PageNumber = 1;
    }

    protected void OnPageChanged(int pageNumber)
    {
        if (pageNumber < 1 || (TotalPages > 0 && pageNumber > TotalPages))
        {
            return;
        }

        PageNumber = pageNumber;
    }

    protected void OnPageSizeChanged(ChangeEventArgs e)
    {
        if (int.TryParse(e.Value?.ToString(), out var size) && size > 0)
        {
            PageSize = size;
            PageNumber = 1;
        }
    }

    protected async Task ExportDepartmentsAsync(string format)
    {
        if (IsExporting)
        {
            return;
        }

        IsExporting = true;
        ErrorMessage = null;

        try
        {
            var bytes = await DepartmentService.ExportDepartmentsAsync(format);
            var extension = ExportFormats.GetExtension(format);
            var fileName = $"departments_{DateTime.UtcNow:yyyyMMdd_HHmmss}.{extension}";
            await JS.InvokeVoidAsync(
                "downloadFile",
                fileName,
                ExportFormats.GetContentType(format),
                Convert.ToBase64String(bytes));

            SuccessMessage = await Localizer.GetString("Departments exported successfully.");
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

    protected void RequestDelete(Department department)
    {
        DepartmentPendingDelete = department;
    }

    protected void CancelDelete()
    {
        if (!IsDeleting)
        {
            DepartmentPendingDelete = null;
        }
    }

    protected async Task ConfirmDeleteAsync()
    {
        if (DepartmentPendingDelete == null || IsDeleting)
        {
            return;
        }

        IsDeleting = true;
        ErrorMessage = null;
        var target = DepartmentPendingDelete;

        try
        {
            await DepartmentService.DeleteDepartment(target.DepartmentId);
            Departments.RemoveAll(d => d.DepartmentId == target.DepartmentId);
            if (PageNumber > 1 && PagedDepartments.Count == 0)
            {
                PageNumber--;
            }
            SuccessMessage = await Localizer.GetString("Department {0} was deleted.", target.DepartmentName);
            DepartmentPendingDelete = null;
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Failed to delete department: {0}", ex.Message);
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
                    ? await Localizer.GetString("Department created successfully.")
                    : await Localizer.GetString("Department updated successfully.");
            }
        }
    }
}
