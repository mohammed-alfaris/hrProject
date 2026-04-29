namespace PulseHr.Domain.Entities;

/// <summary>
/// Per-employee schedule override. When present, takes precedence over the department's
/// WorkStartTime/WorkEndTime/WorkDays for grace-period and lateness calculations.
/// Useful for shift workers, half-time contracts, etc.
/// </summary>
public class EmployeeShift
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public TimeOnly WorkStartTime { get; set; }
    public TimeOnly WorkEndTime { get; set; }
    /// <summary>Bitmask: bit 0 = Sunday … bit 6 = Saturday. 31 (Sun-Thu) is the Jordan default.</summary>
    public int WorkDays { get; set; } = 31;
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveUntil { get; set; }
    public string? Notes { get; set; }
    public Employee? Employee { get; set; }
}

public enum ManualCheckInStatus { Pending, Approved, Rejected }

/// <summary>
/// "Forgot to check in" request — employee submits the time, manager/HR reviews.
/// On approval, an AttendanceRecord is created (or check-in/check-out filled in) for that day.
/// </summary>
public class ManualCheckInRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly? CheckInAt { get; set; }
    public TimeOnly? CheckOutAt { get; set; }
    public string Reason { get; set; } = string.Empty;
    public ManualCheckInStatus Status { get; set; } = ManualCheckInStatus.Pending;
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? RejectionNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? Employee { get; set; }
}
