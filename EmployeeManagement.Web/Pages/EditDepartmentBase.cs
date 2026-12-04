using System.Net;
using EmployeeManagement.Models;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components;

namespace EmployeeManagement.Web.Pages;

public class EditDepartmentBase : ComponentBase
{
    [Inject]
    public IDepartmentService DepartmentService { get; set; } = default!;

    [Inject]
    public NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    public ILocalizationService Localizer { get; set; } = default!;

    [Parameter]
    public string? Id { get; set; }

    public Department Department { get; set; } = new();
    public bool IsLoading { get; set; } = true;
    public bool IsSubmitting { get; set; }
    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }

    public bool IsCreateMode => string.IsNullOrWhiteSpace(Id);

    public string L_AddDepartment { get; set; } = "Add Department";
    public string L_EditDepartment { get; set; } = "Edit Department";
    public string L_DepartmentList { get; set; } = "Department List";
    public string L_DepartmentName { get; set; } = "Department Name";
    public string L_Home { get; set; } = "Home";
    public string L_Loading { get; set; } = "Loading department form...";
    public string L_CannotOpen { get; set; } = "Cannot open department";
    public string L_BackToList { get; set; } = "Back to Department List";
    public string L_Cancel { get; set; } = "Cancel";
    public string L_Save { get; set; } = "Save";
    public string L_Saving { get; set; } = "Saving...";

    protected override async Task OnInitializedAsync()
    {
        var strings = await Localizer.GetStrings(
            "Add Department", "Edit Department", "Department List", "Department Name", "Home",
            "Loading department form...", "Cannot open department", "Back to Department List",
            "Cancel", "Save", "Saving...");

        L_AddDepartment = strings["Add Department"];
        L_EditDepartment = strings["Edit Department"];
        L_DepartmentList = strings["Department List"];
        L_DepartmentName = strings["Department Name"];
        L_Home = strings["Home"];
        L_Loading = strings["Loading department form..."];
        L_CannotOpen = strings["Cannot open department"];
        L_BackToList = strings["Back to Department List"];
        L_Cancel = strings["Cancel"];
        L_Save = strings["Save"];
        L_Saving = strings["Saving..."];
    }

    protected override async Task OnParametersSetAsync()
    {
        await LoadDataAsync();
    }

    protected async Task LoadDataAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        SuccessMessage = null;

        try
        {
            if (string.IsNullOrWhiteSpace(Id))
            {
                Department = new Department { DepartmentName = string.Empty };
                return;
            }

            if (!int.TryParse(Id, out var departmentId) || departmentId <= 0)
            {
                ErrorMessage = await Localizer.GetString("Invalid department ID '{0}'.", Id);
                return;
            }

            var loaded = await DepartmentService.GetDepartment(departmentId);
            if (loaded == null)
            {
                ErrorMessage = await Localizer.GetString("Department with ID {0} was not found.", departmentId);
                return;
            }

            Department = loaded;
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Unable to load form data: {0}", ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    protected async Task HandleValidSubmitAsync()
    {
        if (IsSubmitting)
        {
            return;
        }

        IsSubmitting = true;
        ErrorMessage = null;
        SuccessMessage = null;

        try
        {
            Department savedDepartment;
            if (IsCreateMode)
            {
                savedDepartment = await DepartmentService.CreateDepartment(Department);
                SuccessMessage = await Localizer.GetString("Department created successfully.");
                NavigationManager.NavigateTo("/DepartmentList?saved=created");
            }
            else
            {
                savedDepartment = await DepartmentService.UpdateDepartment(Department);
                SuccessMessage = await Localizer.GetString("Department updated successfully.");
                NavigationManager.NavigateTo("/DepartmentList?saved=updated");
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            // The record was changed by somebody else in the meantime.
            ErrorMessage = await Localizer.GetString(
                "This record was modified by another user. Reload the page and apply your changes again.");
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Save failed: {0}", ex.Message);
        }
        finally
        {
            IsSubmitting = false;
        }
    }

    protected void Cancel()
    {
        NavigationManager.NavigateTo("/DepartmentList");
    }
}
