using PulseHr.Domain.Enums;

namespace PulseHr.Domain.Entities;

public class Employee
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string EmployeeCode { get; set; } = string.Empty;
    public string FirstNameAr { get; set; } = string.Empty;
    public string LastNameAr { get; set; } = string.Empty;
    public string FirstNameEn { get; set; } = string.Empty;
    public string LastNameEn { get; set; } = string.Empty;
    public string? NationalId { get; set; }                    // 10-digit Jordan ID — optional (some employees enroll before NID issuance)
    public string? SscNumber { get; set; }
    public DateOnly? BirthDate { get; set; }
    public Gender? Gender { get; set; }
    public MaritalStatus? MaritalStatus { get; set; }
    /// <summary>
    /// Only relevant when MaritalStatus == Married. When the spouse is working they each
    /// claim the individual JOD 9,000 income-tax exemption; when the spouse is not working
    /// the employee claims the family JOD 18,000 exemption. Default false (spouse not working).
    /// </summary>
    public bool IsSpouseWorking { get; set; } = false;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? PhotoUrl { get; set; }

    // Address & emergency
    public string? AddressLine { get; set; }
    public string? City { get; set; }
    public string? EmergencyContactName { get; set; }
    public string? EmergencyContactPhone { get; set; }

    // Banking (for salary deposit)
    public string? BankName { get; set; }
    public string? BankIban { get; set; }

    // Identity expiries (for compliance reminders)
    public DateOnly? NationalIdExpiry { get; set; }
    public string? PassportNumber { get; set; }
    public DateOnly? PassportExpiry { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? JobTitleId { get; set; }
    public Guid? BranchId { get; set; }
    public Guid? ManagerId { get; set; }              // Direct manager (another employee). Null = no manager → manager-step is skipped.
    public EmployeeStatus Status { get; set; } = EmployeeStatus.Active;
    public DateOnly HireDate { get; set; }
    public DateOnly? TerminationDate { get; set; }
    public bool IsSscExempt { get; set; } = false;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    // Navigation
    public Department? Department { get; set; }
    public JobTitle? JobTitle { get; set; }
    public Branch? Branch { get; set; }
    public Employee? Manager { get; set; }
    public ICollection<Contract> Contracts { get; set; } = new List<Contract>();
    public ICollection<SalaryStructure> SalaryStructures { get; set; } = new List<SalaryStructure>();
    public ICollection<LeaveRequest> LeaveRequests { get; set; } = new List<LeaveRequest>();
    public ICollection<AttendanceRecord> AttendanceRecords { get; set; } = new List<AttendanceRecord>();
    public ICollection<EmployeeAdjustment> Adjustments { get; set; } = new List<EmployeeAdjustment>();
}

public enum EmployeeDocumentType
{
    Contract,
    NationalId,
    Passport,
    Certificate,
    BankProof,
    Other,
}

/// <summary>
/// Uploaded paperwork attached to an employee — contract PDFs, NID/passport scans, certificates, etc.
/// File bytes are written to a configured directory; the row records the path + metadata.
/// </summary>
public class EmployeeDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public EmployeeDocumentType Type { get; set; } = EmployeeDocumentType.Other;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    /// <summary>Relative path under the storage root. Never user-facing.</summary>
    public string StoragePath { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateOnly? ExpiresOn { get; set; }
    public Guid? UploadedByUserId { get; set; }
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? Employee { get; set; }
}

public class Holiday
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly Date { get; set; }
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public bool IsPaid { get; set; } = true;
    /// <summary>If null, the holiday applies to every department. Otherwise it's department-specific.</summary>
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
}

public class EmployeeAdjustment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public AdjustmentType Type { get; set; }
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public int? ApplicableMonth { get; set; }
    public int? ApplicableYear { get; set; }
    public bool IsRecurring { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? Employee { get; set; }
}
