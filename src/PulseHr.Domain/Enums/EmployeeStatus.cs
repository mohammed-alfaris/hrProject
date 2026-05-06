namespace PulseHr.Domain.Enums;

public enum EmployeeStatus { Active, Inactive, OnLeave, Terminated }
public enum ContractType { Limited, Unlimited }
public enum Gender { Male, Female }
public enum MaritalStatus { Single, Married, Divorced, Widowed }
public enum LeaveType { Annual, Sick, Maternity, Unpaid }
/// <summary>
/// Leave-request lifecycle. Two-step flow:
///   Submit → PendingManager (or PendingHr if no manager) → PendingHr → Approved
/// SuperAdmin requests auto-approve. Either approver can move the request to Rejected.
/// "Pending" is preserved for legacy rows but new submissions never use it.
/// </summary>
public enum LeaveStatus { Pending, Approved, Rejected, Cancelled, PendingManager, PendingHr }
public enum UserRoleEx { SuperAdmin, HRAdmin, Manager, Employee, ReadOnlyAdmin }
public enum PayrollRunStatus { Draft, UnderReview, Approved, Paid }
public enum PayrollEntryStatus { Calculated, PendingReview, Error }
public enum AllowanceType { Housing, Transport, Technical, Other }
public enum AttendanceType { CheckIn, CheckOut }
public enum UserRole { SuperAdmin, HRAdmin, Manager, Employee }
public enum AdjustmentType { Bonus, Deduction }
public enum EarlyLeaveStatus { PendingManager, PendingHr, Approved, Rejected, Cancelled }
public enum EarlyLeaveDeductionMode { AnnualLeave, Salary }
/// <summary>
/// Personal = employee time (deducts annual balance). Work = company business (no deduction).
/// Both kinds get an attendance credit on approval.
/// </summary>
public enum EarlyLeaveKind { Personal, Work }
