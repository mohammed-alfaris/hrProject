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
    public decimal EntitledDays { get; set; }
    public decimal UsedDays { get; set; }
    /// <summary>Days carried over from the previous year. Counted as part of the available pool.</summary>
    public decimal CarryOverDays { get; set; } = 0m;
    public decimal RemainingDays => EntitledDays + CarryOverDays - UsedDays;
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
    /// <summary>True for half-day leave: DaysRequested counts as 0.5 of a single day.</summary>
    public bool IsHalfDay { get; set; } = false;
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
    public EarlyLeaveStatus Status { get; set; } = EarlyLeaveStatus.PendingManager;

    public Guid? ManagerId { get; set; }              // snapshot of employee.ManagerId at submission
    public DateTimeOffset? ManagerApprovedAt { get; set; }
    public Guid? HrApprovedByUserId { get; set; }
    public DateTimeOffset? HrApprovedAt { get; set; }
    public Guid? RejectedByUserId { get; set; }
    public DateTimeOffset? RejectedAt { get; set; }
    public string? RejectionNote { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Employee? Employee { get; set; }
    public Employee? Manager { get; set; }
}
