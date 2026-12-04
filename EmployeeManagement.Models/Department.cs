using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmployeeManagement.Models;

/// <summary>
/// Represents an organizational department.
/// </summary>
public class Department
{
    public int DepartmentId { get; set; }

    [Required(ErrorMessage = "Department name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Department name must be between 2 and 100 characters.")]
    public string DepartmentName { get; set; } = string.Empty;

    /// <summary>
    /// Number of employees assigned to this department (computed, not persisted).
    /// </summary>
    [NotMapped]
    public int EmployeeCount { get; set; }

    /// <summary>
    /// Optimistic concurrency token. Incremented on every successful update.
    /// </summary>
    public int Version { get; set; } = 1;

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
}

