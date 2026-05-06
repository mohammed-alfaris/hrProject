using PulseHr.Domain.Enums;

namespace PulseHr.Domain.Entities;

public class LeaveType
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;    // ANNUAL, SICK, MATERNITY, UNPAID
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public bool IsPaid { get; set; }
    public int MaxDays { get; set; }
    public int? HalfPayAfterDays { get; set; }           // for sick leave
}

public class LeaveBalance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public int Year { get; set; }
    /// <summary>Annual entitlement in HOURS (1 day = 8 hours). Persisted in the renamed column.</summary>
    public decimal EntitledHours { get; set; }
    /// <summary>Hours used so far this year (إجازة days × 8 + مغادرة minutes / 60).</summary>
    public decimal UsedHours { get; set; }
    /// <summary>Hours carried over from the previous year. Counted as part of the available pool.</summary>
    public decimal CarryOverHours { get; set; } = 0m;
    public decimal RemainingHours => EntitledHours + CarryOverHours - UsedHours;

    // Day-named computed accessors for back-compat callers (UI display, response projection).
    // 1 day = 8 hours.
    public decimal EntitledDays => EntitledHours / 8m;
    public decimal UsedDays => UsedHours / 8m;
    public decimal CarryOverDays => CarryOverHours / 8m;
    public decimal RemainingDays => RemainingHours / 8m;

    public Employee? Employee { get; set; }
    public LeaveType? LeaveType { get; set; }
}

public class LeaveRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal DaysRequested { get; set; }
    public string? Reason { get; set; }
    public LeaveStatus Status { get; set; } = LeaveStatus.PendingManager;

    // Two-step approval (mirrors EarlyLeaveRequest)
    /// <summary>Snapshot of <see cref="Employee.ManagerId"/> at submission time. Null if requester had no manager (skip-step).</summary>
    public Guid? ManagerId { get; set; }
    public DateTimeOffset? ManagerApprovedAt { get; set; }
    public Guid? HrApprovedByUserId { get; set; }
    public DateTimeOffset? HrApprovedAt { get; set; }
    public Guid? RejectedByUserId { get; set; }
    public DateTimeOffset? RejectedAt { get; set; }

    /// <summary>Legacy single-step approval; populated by old code paths. New code uses HrApprovedByUserId.</summary>
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? RejectionNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? Employee { get; set; }
    public LeaveType? LeaveType { get; set; }
    public Employee? Manager { get; set; }
}

/// <summary>
/// Manager A delegates leave/مغادرة approvals to manager B for a date range (vacation cover).
/// Approval logic falls back to the delegate when the delegating manager would be the next approver
/// and "now" is within the delegation window.
/// </summary>
public class LeaveDelegation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FromManagerEmployeeId { get; set; }
    public Guid ToManagerEmployeeId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? FromManager { get; set; }
    public Employee? ToManager { get; set; }
}

/// <summary>
/// مغادرة — early-leave permission for a partial-day departure during work hours.
/// Up to 3 hours per request; two-step approval (manager → HR); when both approve,
/// the minutes are auto-deducted from the employee's annual-leave balance.
/// </summary>
public class EarlyLeaveRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int Minutes { get; set; }                  // server-validated: > 0 && ≤ 180
    public string? Reason { get; set; }
    public EarlyLeaveDeductionMode DeductionMode { get; set; } = EarlyLeaveDeductionMode.AnnualLeave;
    /// <summary>
    /// Personal = employee's own time (deducts annual balance on approval).
    /// Work = company business (no balance deduction).
    /// Both kinds get an attendance credit on approval so the absent minutes don't
    /// double-count as "missing" on the dashboard.
    /// </summary>
    public EarlyLeaveKind Kind { get; set; } = EarlyLeaveKind.Personal;
    public EarlyLeaveStatus Status { get; set; } = EarlyLeaveStatus.PendingManager;

    public Guid? ManagerId { get; set; }              // snapshot of employee.ManagerId at submission
    public DateTimeOffset? ManagerApprovedAt { get; set; }
    public Guid? HrApprovedByUserId { get; set; }
    public DateTimeOffset? HrApprovedAt { get; set; }
    public Guid? RejectedByUserId { get; set; }
    public DateTimeOffset? RejectedAt { get; set; }
    public string? RejectionNote { get; set; }

    /// <summary>
    /// When the employee scanned to leave for this مغادرة. NULL when:
    ///   (a) the leave touches WorkStart (no scan needed before the morning leave),
    ///   (b) the leave is unused (employee never scanned), or
    ///   (c) it was filled by the admin via mark-as-taken (in which case ActualOutAt = StartTime).
    /// Phase 15.
    /// </summary>
    public DateTimeOffset? ActualOutAt { get; set; }
    /// <summary>When the employee scanned to return. Mirrors ActualOutAt's semantics.</summary>
    public DateTimeOffset? ActualInAt { get; set; }
    public decimal? ActualOutLat { get; set; }
    public decimal? ActualOutLng { get; set; }
    public decimal? ActualInLat { get; set; }
    public decimal? ActualInLng { get; set; }
    /// <summary>True if the leave-out scan's GPS was inside the branch geofence. NULL if no scan happened.</summary>
    public bool? ActualOutInRange { get; set; }
    public bool? ActualInInRange { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Employee? Employee { get; set; }
    public Employee? Manager { get; set; }
}
