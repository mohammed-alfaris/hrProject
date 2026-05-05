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
/// Rotating one-time QR token displayed on the kiosk page at a branch.
/// Issued by HR/SuperAdmin via /qr/issue (every 5s or on each scan).
/// Consumed by an authenticated employee via /qr/scan — geofence + uniqueness checked.
/// Either expires after 60s or becomes used on first valid scan.
/// </summary>
public class QrAttendanceToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>URL-safe random ~12-char token encoded into the QR payload.</summary>
    public string Token { get; set; } = string.Empty;
    public DateTimeOffset IssuedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    /// <summary>Set when an admin issues a per-user one-off QR. Null = generic kiosk QR.</summary>
    public Guid? BoundUserId { get; set; }
    public Guid? UsedByUserId { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    /// <summary>The branch the kiosk is at — needed for the geofence check on scan.</summary>
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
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
