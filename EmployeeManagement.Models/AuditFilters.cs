namespace EmployeeManagement.Models;

/// <summary>
/// Distinct values available to filter the audit trail.
/// </summary>
public class AuditFilters
{
    public List<string> Actions { get; set; } = new();
    public List<string> EntityTypes { get; set; } = new();
}
