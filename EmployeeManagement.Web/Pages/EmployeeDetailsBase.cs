using EmployeeManagement.Models;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components;

namespace EmployeeManagement.Web.Pages;

public class EmployeeDetailsBase : ComponentBase
{
    [Inject]
    public IEmployeeService EmployeeService { get; set; } = default!;

    [Inject]
    public NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    public ILocalizationService Localizer { get; set; } = default!;

    [Parameter]
    public string? Id { get; set; }

    public Employee? Employee { get; set; }
    public bool IsLoading { get; set; } = true;
    public bool IsDeleting { get; set; }
    public bool ConfirmDeleteVisible { get; set; }
    public string? ErrorMessage { get; set; }

    public string L_EmployeeDetails { get; set; } = "Employee Details";
    public string L_EmployeeList { get; set; } = "Employee List";
    public string L_Home { get; set; } = "Home";
    public string L_Details { get; set; } = "Details";
    public string L_Loading { get; set; } = "Loading employee details...";
    public string L_UnableToDisplay { get; set; } = "Unable to display employee";
    public string L_BackToList { get; set; } = "Back to List";
    public string L_Retry { get; set; } = "Retry";
    public string L_EmployeeId { get; set; } = "Employee ID";
    public string L_FirstName { get; set; } = "First Name";
    public string L_LastName { get; set; } = "Last Name";
    public string L_Email { get; set; } = "Email";
    public string L_DateOfBirth { get; set; } = "Date of Birth";
    public string L_Gender { get; set; } = "Gender";
    public string L_Department { get; set; } = "Department";
    public string L_Unassigned { get; set; } = "Unassigned";
    public string L_Back { get; set; } = "Back";
    public string L_Edit { get; set; } = "Edit";
    public string L_Delete { get; set; } = "Delete";
    public string L_ConfirmDeletion { get; set; } = "Confirm Deletion";
    public string L_Cancel { get; set; } = "Cancel";
    public string L_ConfirmDelete { get; set; } = "Confirm Delete";
    public string L_Deleting { get; set; } = "Deleting...";
    public string L_DeleteQuestion { get; set; } = "Delete {0}?";

    protected override async Task OnInitializedAsync()
    {
        var strings = await Localizer.GetStrings(
            "Employee Details - PageTitle", "Employee List", "Home", "Details",
            "Loading employee details...", "Unable to display employee", "Back to List", "Retry",
            "Employee ID", "First Name", "Last Name", "Email", "Date of Birth", "Gender",
            "Department", "Unassigned", "Back", "Edit", "Delete", "Confirm Deletion", "Cancel",
            "Confirm Delete", "Deleting...", "Delete {0}?");

        L_EmployeeDetails = strings["Employee Details - PageTitle"];
        L_EmployeeList = strings["Employee List"];
        L_Home = strings["Home"];
        L_Details = strings["Details"];
        L_Loading = strings["Loading employee details..."];
        L_UnableToDisplay = strings["Unable to display employee"];
        L_BackToList = strings["Back to List"];
        L_Retry = strings["Retry"];
        L_EmployeeId = strings["Employee ID"];
        L_FirstName = strings["First Name"];
        L_LastName = strings["Last Name"];
        L_Email = strings["Email"];
        L_DateOfBirth = strings["Date of Birth"];
        L_Gender = strings["Gender"];
        L_Department = strings["Department"];
        L_Unassigned = strings["Unassigned"];
        L_Back = strings["Back"];
        L_Edit = strings["Edit"];
        L_Delete = strings["Delete"];
        L_ConfirmDeletion = strings["Confirm Deletion"];
        L_Cancel = strings["Cancel"];
        L_ConfirmDelete = strings["Confirm Delete"];
        L_Deleting = strings["Deleting..."];
        L_DeleteQuestion = strings["Delete {0}?"];
    }

    protected override async Task OnParametersSetAsync()
    {
        await LoadEmployeeAsync();
    }

    protected async Task LoadEmployeeAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        Employee = null;
        ConfirmDeleteVisible = false;

        try
        {
            if (string.IsNullOrWhiteSpace(Id))
            {
                var employeesPage = await EmployeeService.GetEmployees(new EmployeeQueryParameters());
                var employees = employeesPage.Items.ToList();
                if (employees.Count == 0)
                {
                    ErrorMessage = await Localizer.GetString("No employees exist in the directory yet.");
                    return;
                }

                Employee = await EmployeeService.GetEmployee(employees[0].EmployeeId) ?? employees[0];
                return;
            }

            if (!int.TryParse(Id, out var employeeId) || employeeId <= 0)
            {
                ErrorMessage = await Localizer.GetString("Invalid employee ID '{0}'.", Id);
                return;
            }

            var loaded = await EmployeeService.GetEmployee(employeeId);
            if (loaded == null)
            {
                ErrorMessage = await Localizer.GetString("Employee with ID {0} was not found.", employeeId);
                return;
            }

            Employee = loaded;
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Unable to load employee details: {0}", ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    protected void ShowDeleteConfirmation()
    {
        ConfirmDeleteVisible = true;
    }

    protected void CancelDelete()
    {
        if (!IsDeleting)
        {
            ConfirmDeleteVisible = false;
        }
    }

    protected async Task ConfirmDeleteAsync()
    {
        if (Employee == null || IsDeleting)
        {
            return;
        }

        IsDeleting = true;
        try
        {
            await EmployeeService.DeleteEmployee(Employee.EmployeeId);
            NavigationManager.NavigateTo("/EmployeeList");
        }
        catch (Exception ex)
        {
            ErrorMessage = await Localizer.GetString("Failed to delete employee: {0}", ex.Message);
            ConfirmDeleteVisible = false;
        }
        finally
        {
            IsDeleting = false;
        }
    }
}

