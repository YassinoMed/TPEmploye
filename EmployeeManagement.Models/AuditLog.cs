using System.ComponentModel.DataAnnotations;

namespace EmployeeManagement.Models;

/// <summary>
/// Represents an audit trail entry for create/update/delete operations.
/// </summary>
public class AuditLog
{
    public int Id { get; set; }

    [Required]
    [StringLength(50, ErrorMessage = "Entity type must not exceed 50 characters.")]
    public string EntityType { get; set; } = string.Empty; // "Employee" or "Department"

    public int EntityId { get; set; }

    [Required]
    [StringLength(20, ErrorMessage = "Action must not exceed 20 characters.")]
    public string Action { get; set; } = string.Empty; // "Created", "Updated", "Deleted"

    [StringLength(2000, ErrorMessage = "Details must not exceed 2000 characters.")]
    public string? Details { get; set; } // JSON snapshot of changed fields

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [StringLength(100, ErrorMessage = "User must not exceed 100 characters.")]
    public string? CreatedBy { get; set; } // Username who performed the action
}
