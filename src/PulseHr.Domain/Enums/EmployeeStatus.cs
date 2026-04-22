namespace PulseHr.Domain.Enums;

public enum EmployeeStatus { Active, Inactive, OnLeave, Terminated }
public enum ContractType { Limited, Unlimited }
public enum Gender { Male, Female }
public enum MaritalStatus { Single, Married, Divorced, Widowed }
public enum LeaveType { Annual, Sick, Maternity, Unpaid }
public enum LeaveStatus { Pending, Approved, Rejected, Cancelled }
public enum PayrollRunStatus { Draft, UnderReview, Approved, Paid }
public enum PayrollEntryStatus { Calculated, PendingReview, Error }
public enum AllowanceType { Housing, Transport, Technical, Other }
public enum AttendanceType { CheckIn, CheckOut }
public enum UserRole { SuperAdmin, HRAdmin, Manager, Employee }
public enum AdjustmentType { Bonus, Deduction }
