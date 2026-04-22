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
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<LeaveBalance> LeaveBalances => Set<LeaveBalance>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<SscSettings> SscSettings => Set<SscSettings>();
    public DbSet<TaxBracket> TaxBrackets => Set<TaxBracket>();
    public DbSet<TaxExemption> TaxExemptions => Set<TaxExemption>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<EmployeeAdjustment> EmployeeAdjustments => Set<EmployeeAdjustment>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);

        // Employee
        mb.Entity<Employee>(e =>
        {
            e.ToTable("employees");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.NationalId).IsUnique();
            e.Property(x => x.NationalId).HasMaxLength(10);
            e.Property(x => x.FirstNameAr).HasMaxLength(100);
            e.Property(x => x.LastNameAr).HasMaxLength(100);
            e.Property(x => x.FirstNameEn).HasMaxLength(100);
            e.Property(x => x.LastNameEn).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.SscNumber).HasMaxLength(20);
            e.Property(x => x.EmployeeCode).HasMaxLength(20);
            e.HasOne(x => x.Department).WithMany(d => d.Employees).HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Branch).WithMany(b => b.Employees).HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.JobTitle).WithMany(j => j.Employees).HasForeignKey(x => x.JobTitleId).OnDelete(DeleteBehavior.Restrict);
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

        // AttendanceRecord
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
            e.Property(x => x.EntitledDays).HasPrecision(5, 1);
            e.Property(x => x.UsedDays).HasPrecision(5, 1);
            e.Ignore(x => x.RemainingDays);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.LeaveType).WithMany().HasForeignKey(x => x.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        // LeaveRequest
        mb.Entity<LeaveRequest>(e =>
        {
            e.ToTable("leave_requests");
            e.HasKey(x => x.Id);
            e.Property(x => x.DaysRequested).HasPrecision(5, 1);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.RejectionNote).HasMaxLength(500);
            e.HasOne(x => x.Employee).WithMany(emp => emp.LeaveRequests).HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.LeaveType).WithMany().HasForeignKey(x => x.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);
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
            e.HasOne(x => x.Employee).WithOne().HasForeignKey<AppUser>(x => x.EmployeeId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.RefreshTokens).WithOne(r => r.User).HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // RefreshToken
        mb.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Token).HasMaxLength(500);
            e.Ignore(x => x.IsActive);
        });
    }
}
