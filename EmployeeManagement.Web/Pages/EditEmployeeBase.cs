using System.Net;
using EmployeeManagement.Models;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace EmployeeManagement.Web.Pages;

public class EditEmployeeBase : ComponentBase
{
    protected const long MaxPhotoFileSizeBytes = 2 * 1024 * 1024;
    protected const string DefaultAvatarPath = "images/avatar-default.svg";

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };

    [Inject]
    public IEmployeeService EmployeeService { get; set; } = default!;

    [Inject]
    public IDepartmentService DepartmentService { get; set; } = default!;

    [Inject]
    public NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    public ILocalizationService Localizer { get; set; } = default!;

    [Parameter]
    public string? Id { get; set; }

    public Employee Employee { get; set; } = new();
    public List<Department> Departments { get; set; } = new();
    public bool IsLoading { get; set; } = true;
    public bool IsSubmitting { get; set; }
    public string? ErrorMessage { get; set; }
    public string? SuccessMessage { get; set; }
    public string? PhotoErrorMessage { get; set; }
    public string? PhotoFeedbackMessage { get; set; }
    public bool IsCreateMode => Employee.EmployeeId == 0 && string.IsNullOrWhiteSpace(Id);

    private byte[]? _stagedPhotoBytes;
    private string? _stagedPhotoFileName;
    private string? _stagedPhotoContentType;
    private string? _stagedPreviewDataUrl;
    private bool _pendingPhotoRemoval;

    protected bool HasStagedPhoto => _stagedPhotoBytes != null;
    protected bool HasCustomOrStagedPhoto =>
        HasStagedPhoto
        || (!_pendingPhotoRemoval
            && !string.IsNullOrWhiteSpace(Employee.PhotoPath)
            && !string.Equals(Employee.PhotoPath, DefaultAvatarPath, StringComparison.OrdinalIgnoreCase));

    public string L_AddEmployee { get; set; } = "Add Employee";
    public string L_EditEmployee { get; set; } = "Edit Employee";
    public string L_EmployeeList { get; set; } = "Employee List";
    public string L_Home { get; set; } = "Home";
    public string L_Loading { get; set; } = "Loading employee form...";
    public string L_CannotOpen { get; set; } = "Cannot open employee";
    public string L_BackToList { get; set; } = "Back to Employee List";
    public string L_ProfilePhoto { get; set; } = "Profile Photo";
    public string L_AllowedFormats { get; set; } = "Allowed formats: JPG, JPEG, PNG, WebP (max 2 MB).";
    public string L_ReplacePhoto { get; set; } = "Replace Photo";
    public string L_SelectPhoto { get; set; } = "Select Photo";
    public string L_RevertSelection { get; set; } = "Revert Selection";
    public string L_RemovePhoto { get; set; } = "Remove Photo";
    public string L_FirstName { get; set; } = "First Name";
    public string L_LastName { get; set; } = "Last Name";
    public string L_Email { get; set; } = "Email";
    public string L_DateOfBirth { get; set; } = "Date of Birth";
    public string L_Gender { get; set; } = "Gender";
    public string L_Department { get; set; } = "Department";
    public string L_SelectDepartment { get; set; } = "-- Select Department --";
    public string L_Cancel { get; set; } = "Cancel";
    public string L_Save { get; set; } = "Save";
    public string L_Saving { get; set; } = "Saving...";
    public string L_PhotoPreviewAlt { get; set; } = "Employee profile preview";
    public string L_PhotoUploadLabel { get; set; } = "Profile photo upload";

    protected override async Task OnInitializedAsync()
    {
        var strings = await Localizer.GetStrings(
            "Add Employee", "Edit Employee", "Employee List", "Home", "Loading employee form...",
            "Cannot open employee", "Back to Employee List", "Profile Photo",
            "Allowed formats: JPG, JPEG, PNG, WebP (max 2 MB).", "Replace Photo", "Select Photo",
            "Revert Selection", "Remove Photo", "First Name", "Last Name", "Email", "Date of Birth",
            "Gender", "Department", "-- Select Department --", "Cancel", "Save", "Saving...",
            "Employee profile preview", "Profile photo upload");

        L_AddEmployee = strings["Add Employee"];
        L_EditEmployee = strings["Edit Employee"];
        L_EmployeeList = strings["Employee List"];
        L_Home = strings["Home"];
        L_Loading = strings["Loading employee form..."];
        L_CannotOpen = strings["Cannot open employee"];
        L_BackToList = strings["Back to Employee List"];
        L_ProfilePhoto = strings["Profile Photo"];
        L_AllowedFormats = strings["Allowed formats: JPG, JPEG, PNG, WebP (max 2 MB)."];
        L_ReplacePhoto = strings["Replace Photo"];
        L_SelectPhoto = strings["Select Photo"];
        L_RevertSelection = strings["Revert Selection"];
        L_RemovePhoto = strings["Remove Photo"];
        L_FirstName = strings["First Name"];
        L_LastName = strings["Last Name"];
        L_Email = strings["Email"];
        L_DateOfBirth = strings["Date of Birth"];
        L_Gender = strings["Gender"];
        L_Department = strings["Department"];
        L_SelectDepartment = strings["-- Select Department --"];
        L_Cancel = strings["Cancel"];
        L_Save = strings["Save"];
        L_Saving = strings["Saving..."];
        L_PhotoPreviewAlt = strings["Employee profile preview"];
        L_PhotoUploadLabel = strings["Profile photo upload"];
    }

    protected string DisplayedPhotoUrl
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_stagedPreviewDataUrl))
            {
                return _stagedPreviewDataUrl;
            }

            if (_pendingPhotoRemoval)
            {
                return DefaultAvatarPath;
            }

            return EmployeeService.ResolvePhotoUrl(Employee.PhotoPath);
        }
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
        ResetPhotoStaging();

        try
        {
            Departments = (await DepartmentService.GetDepartments()).ToList();

            if (string.IsNullOrWhiteSpace(Id))
            {
                Employee = new Employee
                {
                    DateOfBirth = new DateTime(1995, 1, 1),
                    Gender = Gender.Male,
                    PhotoPath = DefaultAvatarPath,
                    DepartmentId = 0
                };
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
            ErrorMessage = await Localizer.GetString("Unable to load form data: {0}", ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    protected async Task HandlePhotoSelectedAsync(InputFileChangeEventArgs e)
    {
        PhotoErrorMessage = null;
        PhotoFeedbackMessage = null;

        var file = e.File;
        if (file == null)
        {
            return;
        }

        var extension = Path.GetExtension(file.Name);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            PhotoErrorMessage = await Localizer.GetString("Unsupported image format. Please choose a JPG, JPEG, PNG, or WebP file.");
            return;
        }

        if (file.Size <= 0)
        {
            PhotoErrorMessage = await Localizer.GetString("Selected image file is empty.");
            return;
        }

        if (file.Size > MaxPhotoFileSizeBytes)
        {
            PhotoErrorMessage = await Localizer.GetString("Selected image exceeds the 2 MB maximum size limit.");
            return;
        }

        try
        {
            using var stream = file.OpenReadStream(MaxPhotoFileSizeBytes);
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            var bytes = ms.ToArray();

            var contentType = ResolveContentType(extension, file.ContentType);
            _stagedPhotoBytes = bytes;
            _stagedPhotoFileName = file.Name;
            _stagedPhotoContentType = contentType;
            _stagedPreviewDataUrl = $"data:{contentType};base64,{Convert.ToBase64String(bytes)}";
            _pendingPhotoRemoval = false;
            PhotoFeedbackMessage = await Localizer.GetString(
                "Preview ready ({0}, {1:F1} KB). Click Save to apply.",
                file.Name,
                bytes.Length / 1024.0);
        }
        catch (Exception ex)
        {
            PhotoErrorMessage = await Localizer.GetString("Could not read selected image: {0}", ex.Message);
        }
    }

    protected async Task RemovePhoto()
    {
        PhotoErrorMessage = null;
        _stagedPhotoBytes = null;
        _stagedPhotoFileName = null;
        _stagedPhotoContentType = null;
        _stagedPreviewDataUrl = null;
        _pendingPhotoRemoval = true;
        Employee.PhotoPath = DefaultAvatarPath;
        PhotoFeedbackMessage = await Localizer.GetString("Default avatar selected. Click Save to confirm removal.");
    }

    protected void CancelStagedPhoto()
    {
        PhotoErrorMessage = null;
        PhotoFeedbackMessage = null;
        _stagedPhotoBytes = null;
        _stagedPhotoFileName = null;
        _stagedPhotoContentType = null;
        _stagedPreviewDataUrl = null;
        _pendingPhotoRemoval = false;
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
        PhotoErrorMessage = null;

        try
        {
            var wasCreate = Employee.EmployeeId == 0;
            Employee.Department = null;

            // Client-side pre-check for email uniqueness to give immediate feedback.
            var emailTaken = await EmployeeService.EmailExists(
                Employee.Email,
                wasCreate ? null : Employee.EmployeeId);
            if (emailTaken)
            {
                ErrorMessage = await Localizer.GetString("An employee with email '{0}' already exists.", Employee.Email);
                return;
            }

            Employee savedEmployee;
            if (wasCreate)
            {
                savedEmployee = await EmployeeService.CreateEmployee(Employee);
                // Keep newly created ID so a subsequent retry updates rather than duplicating.
                Employee.EmployeeId = savedEmployee.EmployeeId;
            }
            else
            {
                savedEmployee = await EmployeeService.UpdateEmployee(Employee);
            }

            if (_stagedPhotoBytes != null && !string.IsNullOrWhiteSpace(_stagedPhotoFileName))
            {
                savedEmployee = await EmployeeService.UploadEmployeePhoto(
                    savedEmployee.EmployeeId,
                    _stagedPhotoBytes,
                    _stagedPhotoFileName,
                    _stagedPhotoContentType ?? "image/jpeg");
                Employee.PhotoPath = savedEmployee.PhotoPath;
                ResetPhotoStaging();
            }
            else if (_pendingPhotoRemoval)
            {
                savedEmployee = await EmployeeService.DeleteEmployeePhoto(savedEmployee.EmployeeId);
                Employee.PhotoPath = savedEmployee.PhotoPath;
                ResetPhotoStaging();
            }

            SuccessMessage = await Localizer.GetString(
                wasCreate ? "Employee created successfully." : "Employee updated successfully.");
            NavigationManager.NavigateTo(wasCreate
                ? "/EmployeeList?saved=created"
                : "/EmployeeList?saved=updated");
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
        NavigationManager.NavigateTo("/EmployeeList");
    }

    private void ResetPhotoStaging()
    {
        _stagedPhotoBytes = null;
        _stagedPhotoFileName = null;
        _stagedPhotoContentType = null;
        _stagedPreviewDataUrl = null;
        _pendingPhotoRemoval = false;
        PhotoErrorMessage = null;
        PhotoFeedbackMessage = null;
    }

    private static string ResolveContentType(string extension, string? browserContentType)
    {
        if (!string.IsNullOrWhiteSpace(browserContentType) && browserContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return browserContentType;
        }

        return extension.ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
    }
}
