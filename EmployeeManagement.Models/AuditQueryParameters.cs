namespace EmployeeManagement.Models;

/// <summary>
/// Parameters for filtering, sorting and paging the audit trail.
/// </summary>
public class AuditQueryParameters
{
    /// <summary>Restricts the trail to a single entity type (for example "Employee").</summary>
    public string? EntityType { get; set; }

    /// <summary>Restricts the trail to a single entity identifier.</summary>
    public int? EntityId { get; set; }

    /// <summary>Restricts the trail to a single action (for example "Created").</summary>
    public string? Action { get; set; }

    /// <summary>Restricts the trail to the entries written by a given user.</summary>
    public string? CreatedBy { get; set; }

    /// <summary>Inclusive lower bound on the creation date.</summary>
    public DateTime? From { get; set; }

    /// <summary>Inclusive upper bound on the creation date.</summary>
    public DateTime? To { get; set; }

    public int PageNumber { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}
