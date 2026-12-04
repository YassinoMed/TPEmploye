namespace EmployeeManagement.Models;

/// <summary>
/// Current audit retention policy and the size of the trail.
/// </summary>
public class AuditRetentionInfo
{
    public int RetentionDays { get; set; }

    public DateTime? OldestEntry { get; set; }

    public DateTime? NewestEntry { get; set; }

    public int TotalEntries { get; set; }

    public DateTime NextPurgeDue { get; set; }
}
