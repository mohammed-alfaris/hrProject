using Microsoft.EntityFrameworkCore;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using LeaveTypeEntity = PulseHr.Domain.Entities.LeaveType;

namespace PulseHr.Infrastructure.Persistence;

public static class DbSeeder
{
    public static async Task SeedAsync(PulseHrDbContext db)
    {
        await db.Database.MigrateAsync();

        if (await db.Departments.AnyAsync()) return;

        // Departments
        var deptHr = new Department { Id = Guid.NewGuid(), NameAr = "الموارد البشرية", NameEn = "Human Resources" };
        var deptIt = new Department { Id = Guid.NewGuid(), NameAr = "تقنية المعلومات", NameEn = "Information Technology", WorkStartTime = new TimeOnly(8, 30), WorkEndTime = new TimeOnly(17, 0) };
        var deptFin = new Department { Id = Guid.NewGuid(), NameAr = "المالية", NameEn = "Finance" };
        var deptOps = new Department { Id = Guid.NewGuid(), NameAr = "العمليات", NameEn = "Operations" };
        db.Departments.AddRange(deptHr, deptIt, deptFin, deptOps);

        // Branches
        var branchMain = new Branch
        {
            Id = Guid.NewGuid(),
            NameAr = "المقر الرئيسي - عمّان",
            NameEn = "Head Office - Amman",
            Latitude = 31.9454m,
            Longitude = 35.9284m,
            RadiusMeters = 150
        };
        db.Branches.Add(branchMain);

        // Job Titles
        var jtHrMgr = new JobTitle { Id = Guid.NewGuid(), NameAr = "مدير الموارد البشرية", NameEn = "HR Manager", DepartmentId = deptHr.Id };
        var jtDev = new JobTitle { Id = Guid.NewGuid(), NameAr = "مطوّر برمجيات", NameEn = "Software Developer", DepartmentId = deptIt.Id };
        var jtAcct = new JobTitle { Id = Guid.NewGuid(), NameAr = "محاسب", NameEn = "Accountant", DepartmentId = deptFin.Id };
        db.JobTitles.AddRange(jtHrMgr, jtDev, jtAcct);

        // Leave Types
        var ltAnnual = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "ANNUAL", NameAr = "إجازة سنوية", NameEn = "Annual Leave", IsPaid = true, MaxDays = 21 };
        var ltSick = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "SICK", NameAr = "إجازة مرضية", NameEn = "Sick Leave", IsPaid = true, MaxDays = 14, HalfPayAfterDays = 14 };
        var ltMaternity = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "MATERNITY", NameAr = "إجازة أمومة", NameEn = "Maternity Leave", IsPaid = true, MaxDays = 70 };
        var ltUnpaid = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "UNPAID", NameAr = "إجازة بدون راتب", NameEn = "Unpaid Leave", IsPaid = false, MaxDays = 30 };
        db.LeaveTypes.AddRange(ltAnnual, ltSick, ltMaternity, ltUnpaid);

        // SSC Settings for 2024
        db.SscSettings.Add(new SscSettings
        {
            Id = Guid.NewGuid(),
            EffectiveYear = 2024,
            EmployeeRate = 0.075m,
            EmployerRate = 0.1425m,
            MonthlyCapJod = 3500m,
            IsActive = true
        });

        // Tax Exemption for 2024
        db.TaxExemptions.Add(new TaxExemption
        {
            Id = Guid.NewGuid(),
            EffectiveYear = 2024,
            IndividualAmount = 9000m,
            FamilyAmount = 18000m
        });

        // Tax Brackets for 2024 (Jordan income tax — annual taxable income in JOD)
        db.TaxBrackets.AddRange(
            new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = 2024, LowerBound = 0, UpperBound = 5000m, Rate = 0.05m, SortOrder = 1 },
            new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = 2024, LowerBound = 5000m, UpperBound = 10000m, Rate = 0.10m, SortOrder = 2 },
            new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = 2024, LowerBound = 10000m, UpperBound = 15000m, Rate = 0.15m, SortOrder = 3 },
            new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = 2024, LowerBound = 15000m, UpperBound = 20000m, Rate = 0.20m, SortOrder = 4 },
            new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = 2024, LowerBound = 20000m, UpperBound = null, Rate = 0.25m, SortOrder = 5 }
        );

        // Admin user (password: Admin@123)
        var adminId = Guid.NewGuid();
        db.AppUsers.Add(new AppUser
        {
            Id = adminId,
            Username = "admin",
            Email = "admin@pulsehr.jo",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
            Role = "SuperAdmin",
            IsActive = true
        });

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Seeds Hasan Al-Ahmad — a demo employee used to illustrate the Jordan SSC
    /// declared-salary freeze rule (450 JOD hired Apr 2025, raised to 700 from Jul 2025,
    /// SSC base stays at 450 throughout 2025 and updates to 700 in Jan 2026).
    /// Safe to call on every startup — guards against duplicates individually.
    /// </summary>
    public static async Task SeedHasanAsync(PulseHrDbContext db)
    {
        const string hasanNid = "9870123456";
        if (await db.Employees.AnyAsync(e => e.NationalId == hasanNid)) return;

        // SSC settings for 2025 / 2026
        foreach (var yr in new[] { 2025, 2026 })
        {
            if (!await db.SscSettings.AnyAsync(s => s.EffectiveYear == yr))
                db.SscSettings.Add(new SscSettings
                {
                    Id = Guid.NewGuid(), EffectiveYear = yr,
                    EmployeeRate = 0.075m, EmployerRate = 0.1425m,
                    MonthlyCapJod = 3500m, IsActive = true
                });

            if (!await db.TaxExemptions.AnyAsync(e => e.EffectiveYear == yr))
                db.TaxExemptions.Add(new TaxExemption
                {
                    Id = Guid.NewGuid(), EffectiveYear = yr,
                    IndividualAmount = 9000m, FamilyAmount = 18000m
                });

            if (!await db.TaxBrackets.AnyAsync(b => b.EffectiveYear == yr))
                db.TaxBrackets.AddRange(
                    new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 0,       UpperBound = 5000m,  Rate = 0.05m, SortOrder = 1 },
                    new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 5000m,   UpperBound = 10000m, Rate = 0.10m, SortOrder = 2 },
                    new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 10000m,  UpperBound = 15000m, Rate = 0.15m, SortOrder = 3 },
                    new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 15000m,  UpperBound = 20000m, Rate = 0.20m, SortOrder = 4 },
                    new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 20000m,  UpperBound = null,   Rate = 0.25m, SortOrder = 5 }
                );
        }

        var deptIt   = await db.Departments.FirstOrDefaultAsync(d => d.NameEn == "Information Technology");
        var jtDev    = await db.JobTitles.FirstOrDefaultAsync(j => j.NameEn == "Software Developer");
        var branch   = await db.Branches.FirstOrDefaultAsync();

        var hasan = new Employee
        {
            Id           = Guid.NewGuid(),
            EmployeeCode = "EMP-001",
            FirstNameAr  = "حسن",     LastNameAr  = "الأحمد",
            FirstNameEn  = "Hasan",   LastNameEn  = "Al-Ahmad",
            NationalId   = hasanNid,
            SscNumber    = "112345678",
            HireDate     = new DateOnly(2025, 4, 12),
            Status       = EmployeeStatus.Active,
            IsSscExempt  = false,
            DepartmentId = deptIt?.Id,
            JobTitleId   = jtDev?.Id,
            BranchId     = branch?.Id,
            Gender       = Gender.Male,
            MaritalStatus = MaritalStatus.Single
        };
        db.Employees.Add(hasan);

        db.Contracts.Add(new Contract
        {
            EmployeeId  = hasan.Id,
            Type        = ContractType.Unlimited,
            StartDate   = new DateOnly(2025, 4, 12),
            IsActive    = true
        });

        // Salary 1: 450 JOD at hire — also declares 450 to SSC for 2025
        db.SalaryStructures.Add(new SalaryStructure
        {
            EmployeeId        = hasan.Id,
            BasicSalary       = 450m,
            SscDeclaredSalary = 450m,
            EffectiveFrom     = new DateOnly(2025, 4, 12),
            IsCurrent         = false
        });

        // Salary 2: gross raised to 700 from Jul 1 2025
        // null SscDeclaredSalary → engine looks back to find 450, keeps SSC frozen
        db.SalaryStructures.Add(new SalaryStructure
        {
            EmployeeId        = hasan.Id,
            BasicSalary       = 700m,
            SscDeclaredSalary = null,
            EffectiveFrom     = new DateOnly(2025, 7, 1),
            IsCurrent         = false
        });

        // Salary 3: Jan 1 2026 annual re-declaration — SSC base now 700
        db.SalaryStructures.Add(new SalaryStructure
        {
            EmployeeId        = hasan.Id,
            BasicSalary       = 700m,
            SscDeclaredSalary = 700m,
            EffectiveFrom     = new DateOnly(2026, 1, 1),
            IsCurrent         = true
        });

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Seeds April 2026 attendance records for the demo employee (Hasan).
    /// Work schedule: Sun–Thu, check-in ~08:30, check-out ~17:00.
    /// Safe to call on every startup — guarded against duplicates.
    /// </summary>
    public static async Task SeedAttendanceApril2026Async(PulseHrDbContext db)
    {
        var hasan = await db.Employees.FirstOrDefaultAsync(e => e.NationalId == "9870123456");
        if (hasan == null) return;

        var branch = await db.Branches.FirstOrDefaultAsync();

        // Jordan = UTC+3
        var jordan = TimeSpan.FromHours(3);

        // All 30 days of April 2026
        var workDays = Enumerable.Range(1, 30)
            .Select(d => new DateOnly(2026, 4, d))
            .ToList();

        // IT department work start: 08:30
        var itDept = await db.Departments.FirstOrDefaultAsync(d => d.NameEn == "Information Technology");
        var workStart = itDept?.WorkStartTime ?? new TimeOnly(8, 30);

        var rng = new Random(42);

        foreach (var day in workDays)
        {
            if (await db.AttendanceRecords.AnyAsync(a => a.EmployeeId == hasan.Id && a.Date == day))
                continue;

            int inMinute  = 25 + rng.Next(0, 21);  // 08:25–08:45
            int outMinute = 50 + rng.Next(0, 31);  // 16:50–17:20 (expressed as 16h + 50–80 min → normalised below)
            int outHour   = 16 + outMinute / 60;
            outMinute     = outMinute % 60;

            // LateMinutes: positive = late, negative = early
            var actualCheckIn = new TimeOnly(8, inMinute);
            int lateMinutes = (int)(actualCheckIn - workStart).TotalMinutes;

            var workEnd = itDept?.WorkEndTime ?? new TimeOnly(17, 0);
            var actualCheckOut = new TimeOnly(outHour, outMinute);
            int checkOutLateMinutes = (int)(actualCheckOut - workEnd).TotalMinutes;

            db.AttendanceRecords.Add(new AttendanceRecord
            {
                Id          = Guid.NewGuid(),
                EmployeeId  = hasan.Id,
                Date        = day,
                CheckInAt   = new DateTimeOffset(day.Year, day.Month, day.Day, 8,  inMinute,  0, jordan),
                CheckOutAt  = new DateTimeOffset(day.Year, day.Month, day.Day, outHour, outMinute, 0, jordan),
                CheckInLat  = 31.9454m, CheckInLng  = 35.9284m,
                CheckOutLat = 31.9454m, CheckOutLng = 35.9284m,
                BranchId    = branch?.Id,
                IsWithinGeo = true,
                MockGpsFlag = false,
                LateMinutes = lateMinutes,
                CheckOutLateMinutes = checkOutLateMinutes,
                DeviceId    = "DEMO-DEVICE-001",
            });
        }

        await db.SaveChangesAsync();

        // Backfill LateMinutes for existing records
        await db.Database.ExecuteSqlRawAsync(@"
            UPDATE attendance_records
            SET LateMinutes = DATEDIFF(minute,
                DATEADD(minute, 510,
                    CAST(CAST(CAST(SWITCHOFFSET(CheckInAt, '+03:00') AS datetime2) AS date) AS datetime2)),
                CAST(SWITCHOFFSET(CheckInAt, '+03:00') AS datetime2))
            WHERE CheckInAt IS NOT NULL");

        // Backfill CheckOutLateMinutes for existing records (work end = 17:00 = 1020 min)
        await db.Database.ExecuteSqlRawAsync(@"
            UPDATE attendance_records
            SET CheckOutLateMinutes = DATEDIFF(minute,
                DATEADD(minute, 1020,
                    CAST(CAST(CAST(SWITCHOFFSET(CheckOutAt, '+03:00') AS datetime2) AS date) AS datetime2)),
                CAST(SWITCHOFFSET(CheckOutAt, '+03:00') AS datetime2))
            WHERE CheckOutAt IS NOT NULL");
    }
}
