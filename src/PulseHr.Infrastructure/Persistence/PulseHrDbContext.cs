using Microsoft.EntityFrameworkCore;
using PulseHr.Domain.Entities;

namespace PulseHr.Infrastructure.Persistence;

public class PulseHrDbContext(DbContextOptions<PulseHrDbContext> options) : DbContext(options)
{
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<JobTitle> JobTitles => Set<JobTitle>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<SalaryStructure> SalaryStructures => Set<SalaryStructure>();
    public DbSet<Allowance> Allowances => Set<Allowance>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<PayrollEntry> PayrollEntries => Set<PayrollEntry>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<AttendanceCredit> AttendanceCredits => Set<AttendanceCredit>();
    public DbSet<QrAttendanceToken> QrAttendanceTokens => Set<QrAttendanceToken>();
    public DbSet<EmployeeShift> EmployeeShifts => Set<EmployeeShift>();
    public DbSet<ManualCheckInRequest> ManualCheckInRequests => Set<ManualCheckInRequest>();
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<LeaveBalance> LeaveBalances => Set<LeaveBalance>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<LeaveDelegation> LeaveDelegations => Set<LeaveDelegation>();
    public DbSet<EarlyLeaveRequest> EarlyLeaveRequests => Set<EarlyLeaveRequest>();
    public DbSet<SscSettings> SscSettings => Set<SscSettings>();
    public DbSet<TaxBracket> TaxBrackets => Set<TaxBracket>();
    public DbSet<TaxExemption> TaxExemptions => Set<TaxExemption>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<LoginAudit> LoginAudits => Set<LoginAudit>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<DevicePushToken> DevicePushTokens => Set<DevicePushToken>();
    public DbSet<EmployeeAdjustment> EmployeeAdjustments => Set<EmployeeAdjustment>();
    public DbSet<EmployeeDocument> EmployeeDocuments => Set<EmployeeDocument>();
    public DbSet<OnboardingItemTemplate> OnboardingItemTemplates => Set<OnboardingItemTemplate>();
    public DbSet<EmployeeOnboardingItem> EmployeeOnboardingItems => Set<EmployeeOnboardingItem>();
    public DbSet<Holiday> Holidays => Set<Holiday>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);

        // Employee
        mb.Entity<Employee>(e =>
        {
            e.ToTable("employees");
            e.HasKey(x => x.Id);
            // Unique only when present — allow multiple NULLs (some hires don't have a NID yet).
            e.HasIndex(x => x.NationalId).IsUnique().HasFilter("[NationalId] IS NOT NULL");
            e.Property(x => x.NationalId).HasMaxLength(10);
            e.Property(x => x.FirstNameAr).HasMaxLength(100);
            e.Property(x => x.LastNameAr).HasMaxLength(100);
            e.Property(x => x.FirstNameEn).HasMaxLength(100);
            e.Property(x => x.LastNameEn).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.SscNumber).HasMaxLength(20);
            e.Property(x => x.EmployeeCode).HasMaxLength(20);
            e.Property(x => x.AddressLine).HasMaxLength(300);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.EmergencyContactName).HasMaxLength(150);
            e.Property(x => x.EmergencyContactPhone).HasMaxLength(20);
            e.Property(x => x.BankName).HasMaxLength(100);
            e.Property(x => x.BankIban).HasMaxLength(34);
            e.Property(x => x.PassportNumber).HasMaxLength(20);
            e.HasOne(x => x.Department).WithMany(d => d.Employees).HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Branch).WithMany(b => b.Employees).HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.JobTitle).WithMany(j => j.Employees).HasForeignKey(x => x.JobTitleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Manager).WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.NoAction);
        });

        // EmployeeDocument
        mb.Entity<EmployeeDocument>(e =>
        {
            e.ToTable("employee_documents");
            e.HasKey(x => x.Id);
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
            e.Property(x => x.StoragePath).HasMaxLength(500).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.EmployeeId);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        // OnboardingItemTemplate
        mb.Entity<OnboardingItemTemplate>(e =>
        {
            e.ToTable("onboarding_item_templates");
            e.HasKey(x => x.Id);
            e.Property(x => x.TitleAr).HasMaxLength(200).IsRequired();
            e.Property(x => x.TitleEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.DescriptionAr).HasMaxLength(1000);
            e.Property(x => x.DescriptionEn).HasMaxLength(1000);
        });

        // EmployeeOnboardingItem
        mb.Entity<EmployeeOnboardingItem>(e =>
        {
            e.ToTable("employee_onboarding_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.TitleAr).HasMaxLength(200).IsRequired();
            e.Property(x => x.TitleEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.HasIndex(x => x.EmployeeId);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Template).WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.SetNull);
        });

        // Department
        mb.Entity<Department>(e =>
        {
            e.ToTable("departments");
            e.HasKey(x => x.Id);
            e.Property(x => x.NameAr).HasMaxLength(200);
            e.Property(x => x.NameEn).HasMaxLength(200);
        });

        // JobTitle
        mb.Entity<JobTitle>(e =>
        {
            e.ToTable("job_titles");
            e.HasKey(x => x.Id);
            e.Property(x => x.NameAr).HasMaxLength(200);
            e.Property(x => x.NameEn).HasMaxLength(200);
            e.HasOne(x => x.Department).WithMany(d => d.JobTitles).HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ReportsToJobTitle).WithMany(j => j.Subordinates)
             .HasForeignKey(x => x.ReportsToJobTitleId).OnDelete(DeleteBehavior.Restrict);
        });

        // Branch
        mb.Entity<Branch>(e =>
        {
            e.ToTable("branches");
            e.HasKey(x => x.Id);
            e.Property(x => x.NameAr).HasMaxLength(200);
            e.Property(x => x.NameEn).HasMaxLength(200);
            e.Property(x => x.Latitude).HasPrecision(9, 6);
            e.Property(x => x.Longitude).HasPrecision(9, 6);
        });

        // Contract
        mb.Entity<Contract>(e =>
        {
            e.ToTable("contracts");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Employee).WithMany(emp => emp.Contracts).HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        // SalaryStructure
        mb.Entity<SalaryStructure>(e =>
        {
            e.ToTable("salary_structures");
            e.HasKey(x => x.Id);
            e.Property(x => x.BasicSalary).HasPrecision(12, 3);
            e.Property(x => x.SscDeclaredSalary).HasPrecision(12, 3);
            e.HasOne(x => x.Employee).WithMany(emp => emp.SalaryStructures).HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        // Allowance
        mb.Entity<Allowance>(e =>
        {
            e.ToTable("allowances");
            e.HasKey(x => x.Id);
            e.Property(x => x.Amount).HasPrecision(12, 3);
            e.Property(x => x.NameAr).HasMaxLength(200);
            e.Property(x => x.NameEn).HasMaxLength(200);
            e.HasOne(x => x.SalaryStructure).WithMany(s => s.Allowances).HasForeignKey(x => x.SalaryStructureId).OnDelete(DeleteBehavior.Cascade);
        });

        // PayrollRun
        mb.Entity<PayrollRun>(e =>
        {
            e.ToTable("payroll_runs");
            e.HasKey(x => x.Id);
            e.Property(x => x.TotalGross).HasPrecision(15, 3);
            e.Property(x => x.TotalSscEmployee).HasPrecision(12, 3);
            e.Property(x => x.TotalSscEmployer).HasPrecision(12, 3);
            e.Property(x => x.TotalTax).HasPrecision(12, 3);
            e.Property(x => x.TotalNet).HasPrecision(15, 3);
            e.HasIndex(x => new { x.Month, x.Year }).IsUnique();
        });

        // PayrollEntry
        mb.Entity<PayrollEntry>(e =>
        {
            e.ToTable("payroll_entries");
            e.HasKey(x => x.Id);
            e.Property(x => x.BasicSalary).HasPrecision(12, 3);
            e.Property(x => x.TotalAllowances).HasPrecision(12, 3);
            e.Property(x => x.GrossSalary).HasPrecision(12, 3);
            e.Property(x => x.SscBase).HasPrecision(12, 3);
            e.Property(x => x.SscEmployeeShare).HasPrecision(10, 3);
            e.Property(x => x.SscEmployerShare).HasPrecision(10, 3);
            e.Property(x => x.TaxableIncome).HasPrecision(15, 3);
            e.Property(x => x.IncomeTaxMonthly).HasPrecision(10, 3);
            e.Property(x => x.TotalBonuses).HasPrecision(10, 3);
            e.Property(x => x.OtherDeductions).HasPrecision(10, 3);
            e.Property(x => x.NetSalary).HasPrecision(12, 3);
            e.Property(x => x.BankAccount).HasMaxLength(50);
            e.HasOne(x => x.PayrollRun).WithMany(r => r.Entries).HasForeignKey(x => x.PayrollRunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });

        // EmployeeAdjustment
        mb.Entity<EmployeeAdjustment>(e =>
        {
            e.ToTable("employee_adjustments");
            e.HasKey(x => x.Id);
            e.Property(x => x.NameAr).HasMaxLength(200);
            e.Property(x => x.NameEn).HasMaxLength(200);
            e.Property(x => x.Amount).HasPrecision(12, 3);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasOne(x => x.Employee).WithMany(emp => emp.Adjustments).HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        // AttendanceRecord — Phase 15: single envelope per (Employee, Date). Multi-segment retired.
        mb.Entity<AttendanceRecord>(e =>
        {
            e.ToTable("attendance_records");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.EmployeeId, x.Date }).IsUnique();
            e.Property(x => x.CheckInLat).HasPrecision(9, 6);
            e.Property(x => x.CheckInLng).HasPrecision(9, 6);
            e.Property(x => x.CheckOutLat).HasPrecision(9, 6);
            e.Property(x => x.CheckOutLng).HasPrecision(9, 6);
            e.Property(x => x.DeviceId).HasMaxLength(100);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.HasOne(x => x.Employee).WithMany(emp => emp.AttendanceRecords).HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });

        // AttendanceCredit
        mb.Entity<AttendanceCredit>(e =>
        {
            e.ToTable("attendance_credits");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.EmployeeId, x.Date });
            e.Property(x => x.Mode).HasMaxLength(20);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        // QrAttendanceToken — rotating one-time QR codes for the kiosk check-in flow.
        mb.Entity<QrAttendanceToken>(e =>
        {
            e.ToTable("qr_attendance_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Token).HasMaxLength(32).IsRequired();
            e.HasIndex(x => x.Token).IsUnique();
            // Lookup pattern: "active token for this branch" + cleanup queries by ExpiresAt.
            e.HasIndex(x => new { x.BranchId, x.ExpiresAt });
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });

        // LeaveType
        mb.Entity<LeaveType>(e =>
        {
            e.ToTable("leave_types");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(20);
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.NameAr).HasMaxLength(200);
            e.Property(x => x.NameEn).HasMaxLength(200);
        });

        // LeaveBalance
        mb.Entity<LeaveBalance>(e =>
        {
            e.ToTable("leave_balances");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.EmployeeId, x.LeaveTypeId, x.Year }).IsUnique();
            e.Property(x => x.EntitledHours).HasPrecision(9, 4);
            e.Property(x => x.UsedHours).HasPrecision(9, 4);
            e.Property(x => x.CarryOverHours).HasPrecision(9, 4);
            // All day-named accessors are computed from hours.
            e.Ignore(x => x.EntitledDays);
            e.Ignore(x => x.UsedDays);
            e.Ignore(x => x.CarryOverDays);
            e.Ignore(x => x.RemainingDays);
            e.Ignore(x => x.RemainingHours);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.LeaveType).WithMany().HasForeignKey(x => x.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        // LeaveDelegation
        mb.Entity<LeaveDelegation>(e =>
        {
            e.ToTable("leave_delegations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasIndex(x => new { x.FromManagerEmployeeId, x.StartDate, x.EndDate });
            e.HasOne(x => x.FromManager).WithMany().HasForeignKey(x => x.FromManagerEmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ToManager).WithMany().HasForeignKey(x => x.ToManagerEmployeeId).OnDelete(DeleteBehavior.NoAction);
        });

        // LeaveRequest
        mb.Entity<LeaveRequest>(e =>
        {
            e.ToTable("leave_requests");
            e.HasKey(x => x.Id);
            e.Property(x => x.DaysRequested).HasPrecision(9, 4);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.RejectionNote).HasMaxLength(500);
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Employee).WithMany(emp => emp.LeaveRequests).HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.LeaveType).WithMany().HasForeignKey(x => x.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Manager).WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.NoAction);
        });

        // EarlyLeaveRequest (مغادرة) — Phase 15: gains ActualOutAt/ActualInAt + GPS bookends
        mb.Entity<EarlyLeaveRequest>(e =>
        {
            e.ToTable("early_leave_requests");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.EmployeeId, x.Date });
            e.HasIndex(x => x.Status);
            // Hot path for the scan classifier — find approved leaves for a date.
            e.HasIndex(x => new { x.Date, x.Status });
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.RejectionNote).HasMaxLength(500);
            e.Property(x => x.ActualOutLat).HasPrecision(9, 6);
            e.Property(x => x.ActualOutLng).HasPrecision(9, 6);
            e.Property(x => x.ActualInLat).HasPrecision(9, 6);
            e.Property(x => x.ActualInLng).HasPrecision(9, 6);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Manager).WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.NoAction);
        });

        // SscSettings
        mb.Entity<SscSettings>(e =>
        {
            e.ToTable("ssc_settings");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.EffectiveYear).IsUnique();
            e.Property(x => x.EmployeeRate).HasPrecision(5, 4);
            e.Property(x => x.EmployerRate).HasPrecision(5, 4);
            e.Property(x => x.MonthlyCapJod).HasPrecision(10, 3);
        });

        // TaxBracket
        mb.Entity<TaxBracket>(e =>
        {
            e.ToTable("tax_brackets");
            e.HasKey(x => x.Id);
            e.Property(x => x.LowerBound).HasPrecision(12, 3);
            e.Property(x => x.UpperBound).HasPrecision(12, 3);
            e.Property(x => x.Rate).HasPrecision(5, 4);
        });

        // TaxExemption
        mb.Entity<TaxExemption>(e =>
        {
            e.ToTable("tax_exemptions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.EffectiveYear).IsUnique();
            e.Property(x => x.IndividualAmount).HasPrecision(12, 3);
            e.Property(x => x.FamilyAmount).HasPrecision(12, 3);
        });

        // AppUser
        mb.Entity<AppUser>(e =>
        {
            e.ToTable("app_users");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Username).IsUnique();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Username).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.PasswordHash).HasMaxLength(500);
            e.Property(x => x.Role).HasMaxLength(50);
            e.Property(x => x.Locale).HasMaxLength(10);
            e.Property(x => x.FcmToken).HasMaxLength(1024);
            e.Property(x => x.FcmPlatform).HasMaxLength(20);
            e.HasOne(x => x.Employee).WithOne().HasForeignKey<AppUser>(x => x.EmployeeId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.RefreshTokens).WithOne(r => r.User).HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Holiday
        mb.Entity<Holiday>(e =>
        {
            e.ToTable("holidays");
            e.HasKey(x => x.Id);
            // Composite uniqueness: same date can exist for different departments. NULL DepartmentId = global.
            e.HasIndex(x => new { x.Date, x.DepartmentId }).IsUnique();
            e.Property(x => x.NameAr).HasMaxLength(200);
            e.Property(x => x.NameEn).HasMaxLength(200);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Cascade);
        });

        // EmployeeShift
        mb.Entity<EmployeeShift>(e =>
        {
            e.ToTable("employee_shifts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => new { x.EmployeeId, x.EffectiveFrom });
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        // ManualCheckInRequest
        mb.Entity<ManualCheckInRequest>(e =>
        {
            e.ToTable("manual_checkin_requests");
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            e.Property(x => x.RejectionNote).HasMaxLength(500);
            e.HasIndex(x => new { x.EmployeeId, x.Date });
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        // RefreshToken
        mb.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.Ignore(x => x.IsActive);
        });

        // LoginAudit
        mb.Entity<LoginAudit>(e =>
        {
            e.ToTable("login_audits");
            e.HasKey(x => x.Id);
            e.Property(x => x.Username).HasMaxLength(100).IsRequired();
            e.Property(x => x.FailureReason).HasMaxLength(50);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.Property(x => x.UserAgent).HasMaxLength(500);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.At);
        });

        // Notification
        mb.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Role).HasMaxLength(50);
            e.Property(x => x.TitleAr).HasMaxLength(200).IsRequired();
            e.Property(x => x.TitleEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.BodyAr).HasMaxLength(1000);
            e.Property(x => x.BodyEn).HasMaxLength(1000);
            e.Property(x => x.Url).HasMaxLength(500);
            e.HasIndex(x => new { x.UserId, x.IsRead });
            e.HasIndex(x => new { x.Role, x.CreatedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // DevicePushToken
        mb.Entity<DevicePushToken>(e =>
        {
            e.ToTable("device_push_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Token).HasMaxLength(1024).IsRequired();
            e.Property(x => x.Platform).HasMaxLength(20).IsRequired();
            e.Property(x => x.DeviceModel).HasMaxLength(100);
            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
