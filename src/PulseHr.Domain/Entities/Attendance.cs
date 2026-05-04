namespace PulseHr.Domain.Entities;

public class AttendanceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public DateTimeOffset? CheckInAt { get; set; }
    public DateTimeOffset? CheckOutAt { get; set; }
    public decimal? CheckInLat { get; set; }
    public decimal? CheckInLng { get; set; }
    public decimal? CheckOutLat { get; set; }
    public decimal? CheckOutLng { get; set; }
    public Guid? BranchId { get; set; }
    public bool IsWithinGeo { get; set; }
    public string? DeviceId { get; set; }
    public string? IpAddress { get; set; }
    public bool MockGpsFlag { get; set; }
    public int? LateMinutes { get; set; }
    public int? CheckOutLateMinutes { get; set; }
    public string? Notes { get; set; }
    /// <summary>
    /// Optional link to the مغادرة request that produced this segment (for audit / future expand-row UI).
    /// Nullable; v1 ships empty — population is a follow-up.
    /// </summary>
    public Guid? SourceEarlyLeaveRequestId { get; set; }
    public Employee? Employee { get; set; }
    public Branch? Branch { get; set; }
    public EarlyLeaveRequest? SourceEarlyLeaveRequest { get; set; }
}

/// <summary>
/// Records minutes of lateness already addressed (via salary or leave deduction) on a specific
/// attendance date. Used by the monthly attendance view to subtract from cumulative missing.
/// </summary>
public class AttendanceCredit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public int Minutes { get; set; }
    public string? Mode { get; set; }   // "salary" or "leave"
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? Employee { get; set; }
}
