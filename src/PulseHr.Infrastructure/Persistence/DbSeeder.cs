using Microsoft.EntityFrameworkCore;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using LeaveTypeEntity = PulseHr.Domain.Entities.LeaveType;

namespace PulseHr.Infrastructure.Persistence;

public static class DbSeeder
{
    private static int MinutesBetween(TimeOnly later, TimeOnly earlier) =>
        (later.Hour * 60 + later.Minute) - (earlier.Hour * 60 + earlier.Minute);

    /// <summary>
    /// One-time backfill: recompute LateMinutes / CheckOutLateMinutes on every existing
    /// attendance record using its stored CheckInAt/CheckOutAt and its employee's
    /// department schedule. Safe to run every startup; idempotent.
    /// </summary>
    /// <summary>
    /// Idempotent backfill that ensures every active employee has an attendance record for
    /// every Sun-Thu working day from <paramref name="from"/> through <paramref name="to"/>,
    /// skipping public holidays and approved leave dates. Existing records are not modified.
    /// </summary>
    public static async Task BackfillAttendanceForRangeAsync(PulseHrDbContext db, DateOnly from, DateOnly to)
    {
        if (from > to) return;
        var employees = await db.Employees
            .Include(e => e.Department)
            .Where(e => e.Status == EmployeeStatus.Active)
            .ToListAsync();
        if (employees.Count == 0) return;

        var holidayDates = (await db.Holidays
            .Where(h => h.Date >= from && h.Date <= to)
            .Select(h => h.Date)
            .ToListAsync()).ToHashSet();

        var approvedLeaveDaysByEmp = new Dictionary<Guid, HashSet<DateOnly>>();
        var leaves = await db.LeaveRequests
            .Where(l => l.Status == LeaveStatus.Approved && l.EndDate >= from && l.StartDate <= to)
            .ToListAsync();
        foreach (var l in leaves)
        {
            if (!approvedLeaveDaysByEmp.TryGetValue(l.EmployeeId, out var set))
            {
                set = new HashSet<DateOnly>();
                approvedLeaveDaysByEmp[l.EmployeeId] = set;
            }
            for (var d = l.StartDate; d <= l.EndDate; d = d.AddDays(1))
                if (d >= from && d <= to) set.Add(d);
        }

        var existing = await db.AttendanceRecords
            .Where(a => a.Date >= from && a.Date <= to)
            .Select(a => new { a.EmployeeId, a.Date })
            .ToListAsync();
        var existingSet = new HashSet<(Guid, DateOnly)>(existing.Select(x => (x.EmployeeId, x.Date)));

        var branch = await db.Branches.FirstAsync();
        var rng = new Random((int)((from.DayNumber * 31) ^ to.DayNumber));
        var jordanOffset = TimeSpan.FromHours(3);
        var added = 0;

        foreach (var emp in employees)
        {
            var dept = emp.Department;
            var workStart = dept?.WorkStartTime ?? new TimeOnly(8, 30);
            var workEnd = dept?.WorkEndTime ?? new TimeOnly(17, 0);
            approvedLeaveDaysByEmp.TryGetValue(emp.Id, out var leaveDays);

            for (var date = from; date <= to; date = date.AddDays(1))
            {
                var dow = date.DayOfWeek;
                if (dow == DayOfWeek.Friday || dow == DayOfWeek.Saturday) continue;
                if (holidayDates.Contains(date)) continue;
                if (leaveDays != null && leaveDays.Contains(date)) continue;
                if (existingSet.Contains((emp.Id, date))) continue;

                int startOffset = rng.Next(-15, 16);
                int endOffset = rng.Next(-10, 31);
                var checkIn = workStart.AddMinutes(startOffset);
                var checkOut = workEnd.AddMinutes(endOffset);
                int lateMinutes = MinutesBetween(checkIn, workStart);
                int checkOutLateMinutes = MinutesBetween(checkOut, workEnd);

                db.AttendanceRecords.Add(new AttendanceRecord
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = emp.Id,
                    Date = date,
                    CheckInAt = new DateTimeOffset(date.Year, date.Month, date.Day, checkIn.Hour, checkIn.Minute, 0, jordanOffset),
                    CheckOutAt = new DateTimeOffset(date.Year, date.Month, date.Day, checkOut.Hour, checkOut.Minute, 0, jordanOffset),
                    CheckInLat = 31.9454m, CheckInLng = 35.9284m,
                    CheckOutLat = 31.9454m, CheckOutLng = 35.9284m,
                    BranchId = branch.Id,
                    IsWithinGeo = true,
                    MockGpsFlag = false,
                    LateMinutes = lateMinutes,
                    CheckOutLateMinutes = checkOutLateMinutes,
                    DeviceId = "DEMO-" + emp.EmployeeCode,
                });
                added++;
            }
        }

        if (added > 0) await db.SaveChangesAsync();
    }

    /// <summary>
    /// Idempotent backfill: ensure every active employee has a corresponding AppUser login
    /// with Role=Employee, username=lowercase first name, password "Emp@123". Used by the
    /// mobile app's self-service /me endpoints. Safe to run on every startup.
    /// </summary>
    /// <summary>
    /// Idempotent backfill: assigns managers in the demo dataset so the dual-step
    /// approval flow has both branches:
    ///   - HR (Ahmad, Manager) is the manager of HR Specialist (Noor)
    ///   - IT (Omar, Senior Developer) is the manager of Sara and Rana (Software Developers)
    ///   - Operations (Khaled) and Finance (Yousef, Layla) — no managers (skip-step)
    /// </summary>
    public static async Task BackfillManagersAsync(PulseHrDbContext db)
    {
        var employees = await db.Employees.ToListAsync();
        if (employees.Count == 0) return;
        Employee? Find(string code) => employees.FirstOrDefault(e => e.EmployeeCode == code);
        var ahmad = Find("EMP-003");   // HR Manager
        var omar  = Find("EMP-001");   // Senior IT Dev
        var noor  = Find("EMP-004");   // HR Specialist
        var sara  = Find("EMP-002");   // IT Dev
        var rana  = Find("EMP-008");   // IT Dev
        bool dirty = false;
        if (noor != null && ahmad != null && noor.ManagerId != ahmad.Id) { noor.ManagerId = ahmad.Id; dirty = true; }
        if (sara != null && omar  != null && sara.ManagerId  != omar.Id)  { sara.ManagerId  = omar.Id;  dirty = true; }
        if (rana != null && omar  != null && rana.ManagerId  != omar.Id)  { rana.ManagerId  = omar.Id;  dirty = true; }
        if (dirty) await db.SaveChangesAsync();
    }

    /// <summary>
    /// Removes any attendance record for today (Jordan time) so the mobile app's
    /// check-in flow always starts from a clean state. Runs every startup; cheap.
    /// </summary>
    public static async Task ClearTodayAttendanceAsync(PulseHrDbContext db)
    {
        var jordanNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3));
        var today = DateOnly.FromDateTime(jordanNow.DateTime);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM attendance_records WHERE [Date] = {today}");
    }

    /// <summary>
    /// Idempotent: ensures the `admin` AppUser is linked to a real Employee record so the
    /// HR admin gets the full self-service surface (check-in/out, leave balance, payslip,
    /// profile) on top of their HRAdmin role. Creates EMP-000 ("Admin User") with contract,
    /// salary structure, and 2026 leave balances if the admin user isn't already linked.
    /// </summary>
    public static async Task BackfillAdminEmployeeAsync(PulseHrDbContext db)
    {
        var admin = await db.AppUsers.FirstOrDefaultAsync(u => u.Username == "admin");
        if (admin == null) return;
        if (admin.EmployeeId != null && await db.Employees.AnyAsync(e => e.Id == admin.EmployeeId)) return;

        // Reuse an existing EMP-000 if it's around (e.g. from a partial earlier run)
        var existing = await db.Employees.FirstOrDefaultAsync(e => e.EmployeeCode == "EMP-000");
        if (existing != null)
        {
            admin.EmployeeId = existing.Id;
            await db.SaveChangesAsync();
            return;
        }

        var branch = await db.Branches.FirstOrDefaultAsync();
        var deptHr = await db.Departments.FirstOrDefaultAsync(d => d.NameEn == "Human Resources");
        if (branch == null || deptHr == null) return;
        var jtHrMgr = await db.JobTitles.FirstOrDefaultAsync(j => j.NameEn == "HR Manager")
                      ?? await db.JobTitles.FirstAsync(j => j.DepartmentId == deptHr.Id);

        var hireDate = new DateOnly(2018, 1, 1);
        var emp = new Employee
        {
            Id = Guid.NewGuid(),
            EmployeeCode = "EMP-000",
            FirstNameAr = "مدير", LastNameAr = "النظام",
            FirstNameEn = "Admin", LastNameEn = "User",
            NationalId = "9876543200", SscNumber = "112345000",
            HireDate = hireDate, Status = EmployeeStatus.Active,
            DepartmentId = deptHr.Id, JobTitleId = jtHrMgr.Id, BranchId = branch.Id,
            Gender = Gender.Male, MaritalStatus = MaritalStatus.Married,
            Phone = "+962791111000", Email = admin.Email,
            IsSscExempt = false,
        };
        db.Employees.Add(emp);

        db.Contracts.Add(new Contract
        {
            EmployeeId = emp.Id,
            Type = ContractType.Unlimited,
            StartDate = hireDate,
            IsActive = true,
        });

        db.SalaryStructures.Add(new SalaryStructure
        {
            EmployeeId = emp.Id,
            BasicSalary = 2200m,
            SscDeclaredSalary = 2200m,
            EffectiveFrom = hireDate,
            IsCurrent = true,
        });

        var ltAnnual = await db.LeaveTypes.FirstOrDefaultAsync(l => l.Code == "ANNUAL");
        var ltSick = await db.LeaveTypes.FirstOrDefaultAsync(l => l.Code == "SICK");
        if (ltAnnual != null)
            db.LeaveBalances.Add(new LeaveBalance { EmployeeId = emp.Id, LeaveTypeId = ltAnnual.Id, Year = 2026, EntitledHours = 21m * 8m, UsedHours = 0m });
        if (ltSick != null)
            db.LeaveBalances.Add(new LeaveBalance { EmployeeId = emp.Id, LeaveTypeId = ltSick.Id, Year = 2026, EntitledHours = 14m * 8m, UsedHours = 0m });

        admin.EmployeeId = emp.Id;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Idempotent: ensures a baseline set of onboarding-template items exists. New employees
    /// auto-instantiate every active template via <c>EmployeesController.Create</c>.
    /// </summary>
    /// <summary>
    /// Idempotent: tops up the leave-types table with the additional Jordanian categories
    /// (paternity, bereavement, marriage, hajj). Skips any code that's already present.
    /// </summary>
    public static async Task BackfillLeaveTypesAsync(PulseHrDbContext db)
    {
        var existing = (await db.LeaveTypes.Select(l => l.Code).ToListAsync()).ToHashSet();
        var seed = new[]
        {
            ("PATERNITY",   "إجازة أبوة",  "Paternity Leave",   true,  3,  (int?)null),
            ("BEREAVEMENT", "إجازة وفاة", "Bereavement Leave", true,  3,  (int?)null),
            ("MARRIAGE",    "إجازة زواج", "Marriage Leave",    true,  3,  (int?)null),
            ("HAJJ",        "إجازة حج",   "Hajj Leave",        true,  14, (int?)null),
        };
        var added = 0;
        foreach (var (code, ar, en, paid, max, half) in seed)
        {
            if (existing.Contains(code)) continue;
            db.LeaveTypes.Add(new LeaveTypeEntity { Code = code, NameAr = ar, NameEn = en, IsPaid = paid, MaxDays = max, HalfPayAfterDays = half });
            added++;
        }
        if (added > 0) await db.SaveChangesAsync();
    }

    public static async Task SeedOnboardingTemplatesAsync(PulseHrDbContext db)
    {
        if (await db.OnboardingItemTemplates.AnyAsync()) return;
        db.OnboardingItemTemplates.AddRange(
            new OnboardingItemTemplate { TitleAr = "توقيع عقد العمل", TitleEn = "Sign employment contract", SortOrder = 1, DueWithinDays = 1, IsActive = true },
            new OnboardingItemTemplate { TitleAr = "تسليم نسخة من الهوية وجواز السفر", TitleEn = "Hand over NID and passport copies", SortOrder = 2, DueWithinDays = 1, IsActive = true },
            new OnboardingItemTemplate { TitleAr = "فتح حساب راتب", TitleEn = "Open salary bank account", SortOrder = 3, DueWithinDays = 3, IsActive = true },
            new OnboardingItemTemplate { TitleAr = "تسليم بطاقة الدخول والمعدات", TitleEn = "Issue access badge and equipment", SortOrder = 4, DueWithinDays = 1, IsActive = true },
            new OnboardingItemTemplate { TitleAr = "إنشاء حساب البريد الإلكتروني والأدوات", TitleEn = "Create email and tooling accounts", SortOrder = 5, DueWithinDays = 1, IsActive = true },
            new OnboardingItemTemplate { TitleAr = "جدولة جلسة التعريفية", TitleEn = "Schedule induction session", SortOrder = 6, DueWithinDays = 7, IsActive = true },
            new OnboardingItemTemplate { TitleAr = "إكمال نموذج الضمان الاجتماعي", TitleEn = "Complete SSC enrollment form", SortOrder = 7, DueWithinDays = 7, IsActive = true },
            new OnboardingItemTemplate { TitleAr = "اجتماع تعارف مع الفريق", TitleEn = "Team intro meeting", SortOrder = 8, DueWithinDays = 14, IsActive = true }
        );
        await db.SaveChangesAsync();
    }

    public static async Task BackfillEmployeeLoginsAsync(PulseHrDbContext db)
    {
        var employees = await db.Employees
            .Where(e => e.Status == EmployeeStatus.Active)
            .ToListAsync();
        var usernames = await db.AppUsers.Select(u => u.Username).ToListAsync();
        var existing = new HashSet<string>(usernames, StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var emp in employees)
        {
            var username = (emp.FirstNameEn ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(username) || existing.Contains(username)) continue;
            db.AppUsers.Add(new AppUser
            {
                Id = Guid.NewGuid(),
                Username = username,
                Email = emp.Email ?? $"{username}@pulsehr.jo",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Emp@123"),
                Role = "Employee",
                EmployeeId = emp.Id,
                IsActive = true,
            });
            existing.Add(username);
            added++;
        }
        if (added > 0) await db.SaveChangesAsync();
    }

    public static async Task BackfillAttendanceLateMinutesAsync(PulseHrDbContext db)
    {
        // Backfill any department with WorkDays = 0 to Sun-Thu (31)
        var deptsMissingWorkDays = await db.Departments.Where(d => d.WorkDays == 0).ToListAsync();
        foreach (var d in deptsMissingWorkDays) d.WorkDays = 31;
        if (deptsMissingWorkDays.Count > 0) await db.SaveChangesAsync();

        var records = await db.AttendanceRecords
            .Include(a => a.Employee)
                .ThenInclude(e => e!.Department)
            .ToListAsync();

        var dirty = 0;
        foreach (var r in records)
        {
            var dept = r.Employee?.Department;
            if (dept?.WorkStartTime is { } workStart && r.CheckInAt is { } ci)
            {
                var local = ci.ToOffset(TimeSpan.FromHours(3));
                var t = new TimeOnly(local.Hour, local.Minute);
                var fresh = MinutesBetween(t, workStart);
                if (r.LateMinutes != fresh) { r.LateMinutes = fresh; dirty++; }
            }
            if (dept?.WorkEndTime is { } workEnd && r.CheckOutAt is { } co)
            {
                var local = co.ToOffset(TimeSpan.FromHours(3));
                var t = new TimeOnly(local.Hour, local.Minute);
                var fresh = MinutesBetween(t, workEnd);
                if (r.CheckOutLateMinutes != fresh) { r.CheckOutLateMinutes = fresh; dirty++; }
            }
        }
        if (dirty > 0) await db.SaveChangesAsync();
    }

    public static async Task SeedAsync(PulseHrDbContext db)
    {
        await db.Database.MigrateAsync();

        if (await db.Departments.AnyAsync()) return;

        var deptHr = new Department { Id = Guid.NewGuid(), NameAr = "الموارد البشرية", NameEn = "Human Resources", WorkStartTime = new TimeOnly(9, 0), WorkEndTime = new TimeOnly(17, 0), WorkDays = 31 };
        var deptIt = new Department { Id = Guid.NewGuid(), NameAr = "تقنية المعلومات", NameEn = "Information Technology", WorkStartTime = new TimeOnly(8, 30), WorkEndTime = new TimeOnly(17, 0), WorkDays = 31 };
        var deptFin = new Department { Id = Guid.NewGuid(), NameAr = "المالية", NameEn = "Finance", WorkStartTime = new TimeOnly(9, 0), WorkEndTime = new TimeOnly(17, 30), WorkDays = 31 };
        var deptOps = new Department { Id = Guid.NewGuid(), NameAr = "العمليات", NameEn = "Operations", WorkStartTime = new TimeOnly(8, 0), WorkEndTime = new TimeOnly(16, 30), WorkDays = 31 };
        db.Departments.AddRange(deptHr, deptIt, deptFin, deptOps);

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

        var jtHrMgr = new JobTitle { Id = Guid.NewGuid(), NameAr = "مدير الموارد البشرية", NameEn = "HR Manager", DepartmentId = deptHr.Id };
        var jtHrSpec = new JobTitle { Id = Guid.NewGuid(), NameAr = "أخصائي موارد بشرية", NameEn = "HR Specialist", DepartmentId = deptHr.Id };
        var jtDev = new JobTitle { Id = Guid.NewGuid(), NameAr = "مطوّر برمجيات", NameEn = "Software Developer", DepartmentId = deptIt.Id };
        var jtSrDev = new JobTitle { Id = Guid.NewGuid(), NameAr = "مطوّر أول", NameEn = "Senior Developer", DepartmentId = deptIt.Id };
        var jtAcct = new JobTitle { Id = Guid.NewGuid(), NameAr = "محاسب", NameEn = "Accountant", DepartmentId = deptFin.Id };
        var jtOpsMgr = new JobTitle { Id = Guid.NewGuid(), NameAr = "مدير العمليات", NameEn = "Operations Manager", DepartmentId = deptOps.Id };
        db.JobTitles.AddRange(jtHrMgr, jtHrSpec, jtDev, jtSrDev, jtAcct, jtOpsMgr);

        var ltAnnual = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "ANNUAL", NameAr = "إجازة سنوية", NameEn = "Annual Leave", IsPaid = true, MaxDays = 21 };
        var ltSick = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "SICK", NameAr = "إجازة مرضية", NameEn = "Sick Leave", IsPaid = true, MaxDays = 14, HalfPayAfterDays = 14 };
        var ltMaternity = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "MATERNITY", NameAr = "إجازة أمومة", NameEn = "Maternity Leave", IsPaid = true, MaxDays = 70 };
        var ltPaternity = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "PATERNITY", NameAr = "إجازة أبوة", NameEn = "Paternity Leave", IsPaid = true, MaxDays = 3 };
        var ltBereavement = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "BEREAVEMENT", NameAr = "إجازة وفاة", NameEn = "Bereavement Leave", IsPaid = true, MaxDays = 3 };
        var ltMarriage = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "MARRIAGE", NameAr = "إجازة زواج", NameEn = "Marriage Leave", IsPaid = true, MaxDays = 3 };
        var ltHajj = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "HAJJ", NameAr = "إجازة حج", NameEn = "Hajj Leave", IsPaid = true, MaxDays = 14 };
        var ltUnpaid = new LeaveTypeEntity { Id = Guid.NewGuid(), Code = "UNPAID", NameAr = "إجازة بدون راتب", NameEn = "Unpaid Leave", IsPaid = false, MaxDays = 30 };
        db.LeaveTypes.AddRange(ltAnnual, ltSick, ltMaternity, ltPaternity, ltBereavement, ltMarriage, ltHajj, ltUnpaid);

        foreach (var yr in new[] { 2024, 2025, 2026 })
        {
            db.SscSettings.Add(new SscSettings
            {
                Id = Guid.NewGuid(), EffectiveYear = yr,
                EmployeeRate = 0.075m, EmployerRate = 0.1425m,
                MonthlyCapJod = 3500m, IsActive = true
            });
            db.TaxExemptions.Add(new TaxExemption
            {
                Id = Guid.NewGuid(), EffectiveYear = yr,
                IndividualAmount = 9000m, FamilyAmount = 18000m
            });
            db.TaxBrackets.AddRange(
                new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 0,      UpperBound = 5000m,  Rate = 0.05m, SortOrder = 1 },
                new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 5000m,  UpperBound = 10000m, Rate = 0.10m, SortOrder = 2 },
                new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 10000m, UpperBound = 15000m, Rate = 0.15m, SortOrder = 3 },
                new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 15000m, UpperBound = 20000m, Rate = 0.20m, SortOrder = 4 },
                new TaxBracket { Id = Guid.NewGuid(), EffectiveYear = yr, LowerBound = 20000m, UpperBound = null,   Rate = 0.25m, SortOrder = 5 }
            );
        }

        // SuperAdmin user is now created in ResetAndSeedDemoAsync (Duaa) — no generic "admin" account.
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Wipes all employee + user data and re-seeds with the production-shaped 4-person setup:
    ///   - Duaa (SuperAdmin, EMP-101) — top of chain, no manager
    ///   - Ayman (ReadOnlyAdmin, EMP-102) — direct report of Duaa
    ///   - Shaban (ReadOnlyAdmin, EMP-103) — direct report of Duaa
    ///   - Mohammed (Employee, EMP-104) — direct report of Ayman
    /// Each gets contract, salary, leave balances, and basic demographics.
    /// Re-runs are idempotent: guarded by the presence of EMP-101.
    /// </summary>
    public static async Task ResetAndSeedDemoAsync(PulseHrDbContext db)
    {
        if (await db.Employees.AnyAsync(e => e.EmployeeCode == "EMP-101")) return;

        // Wipe all employee-dependent data + login state in FK-safe order
        await db.Database.ExecuteSqlRawAsync("DELETE FROM payroll_entries");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM payroll_runs");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM attendance_credits");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM attendance_records");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM manual_checkin_requests WHERE 1=1");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM employee_shifts WHERE 1=1");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM early_leave_requests");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM leave_delegations WHERE 1=1");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM leave_requests");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM leave_balances");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM employee_adjustments");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM employee_documents WHERE 1=1");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM employee_onboarding_items WHERE 1=1");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM allowances");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM salary_structures");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM contracts");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM notifications WHERE 1=1");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM device_push_tokens WHERE 1=1");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM refresh_tokens");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM login_audits WHERE 1=1");
        await db.Database.ExecuteSqlRawAsync("UPDATE employees SET ManagerId = NULL WHERE ManagerId IS NOT NULL");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM app_users");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM employees");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM holidays");

        var branch = await db.Branches.FirstAsync();
        var deptHr = await db.Departments.FirstAsync(d => d.NameEn == "Human Resources");
        var deptIt = await db.Departments.FirstAsync(d => d.NameEn == "Information Technology");

        async Task<JobTitle> EnsureJobTitle(string nameEn, string nameAr, Guid deptId)
        {
            var existing = await db.JobTitles.FirstOrDefaultAsync(j => j.NameEn == nameEn);
            if (existing != null) return existing;
            var jt = new JobTitle { Id = Guid.NewGuid(), NameEn = nameEn, NameAr = nameAr, DepartmentId = deptId };
            db.JobTitles.Add(jt);
            await db.SaveChangesAsync();
            return jt;
        }
        var jtCeo     = await EnsureJobTitle("Chief Executive", "الرئيس التنفيذي", deptHr.Id);
        var jtHrMgr   = await EnsureJobTitle("HR Manager", "مدير الموارد البشرية", deptHr.Id);
        var jtTeamLead = await EnsureJobTitle("Team Lead", "قائد فريق", deptIt.Id);
        var jtDev     = await EnsureJobTitle("Software Developer", "مطوّر برمجيات", deptIt.Id);

        if (deptHr.WorkStartTime == null) { deptHr.WorkStartTime = new TimeOnly(9, 0); deptHr.WorkEndTime = new TimeOnly(17, 0); }
        if (deptIt.WorkStartTime == null) { deptIt.WorkStartTime = new TimeOnly(8, 30); deptIt.WorkEndTime = new TimeOnly(17, 0); }
        await db.SaveChangesAsync();

        var ltAnnual = await db.LeaveTypes.FirstAsync(l => l.Code == "ANNUAL");
        var ltSick = await db.LeaveTypes.FirstAsync(l => l.Code == "SICK");

        // Jordan public + company holidays for 2026 (used by attendance backfill to skip those days)
        db.Holidays.AddRange(
            new Holiday { Date = new DateOnly(2026, 1, 1), NameEn = "New Year's Day", NameAr = "رأس السنة الميلادية" },
            new Holiday { Date = new DateOnly(2026, 3, 20), NameEn = "Eid al-Fitr", NameAr = "عيد الفطر" },
            new Holiday { Date = new DateOnly(2026, 3, 21), NameEn = "Eid al-Fitr (Day 2)", NameAr = "ثاني أيام عيد الفطر" },
            new Holiday { Date = new DateOnly(2026, 3, 22), NameEn = "Eid al-Fitr (Day 3)", NameAr = "ثالث أيام عيد الفطر" },
            new Holiday { Date = new DateOnly(2026, 4, 13), NameEn = "Easter Monday", NameAr = "إثنين الفصح" },
            new Holiday { Date = new DateOnly(2026, 5, 1), NameEn = "Labour Day", NameAr = "عيد العمال" },
            new Holiday { Date = new DateOnly(2026, 5, 25), NameEn = "Independence Day", NameAr = "عيد الاستقلال" },
            new Holiday { Date = new DateOnly(2026, 12, 25), NameEn = "Christmas Day", NameAr = "عيد الميلاد المجيد" }
        );

        // 4 employees — manager hierarchy: Mohammed → Ayman → Duaa; Shaban → Duaa.
        var duaa = new Employee
        {
            EmployeeCode = "EMP-101",
            FirstNameAr = "دعاء", LastNameAr = "العبيد",
            FirstNameEn = "Duaa", LastNameEn = "Al-Obeid",
            NationalId = null,                      // optional now
            SscNumber = "112345101",
            HireDate = new DateOnly(2018, 1, 1), Status = EmployeeStatus.Active,
            DepartmentId = deptHr.Id, JobTitleId = jtCeo.Id, BranchId = branch.Id,
            Gender = Gender.Female, MaritalStatus = MaritalStatus.Married,
            Phone = "+962790000101", Email = "duaa@pulsehr.jo",
            IsSscExempt = false,
        };
        var ayman = new Employee
        {
            EmployeeCode = "EMP-102",
            FirstNameAr = "أيمن", LastNameAr = "الزعبي",
            FirstNameEn = "Ayman", LastNameEn = "Al-Zoubi",
            SscNumber = "112345102",
            HireDate = new DateOnly(2020, 3, 15), Status = EmployeeStatus.Active,
            DepartmentId = deptIt.Id, JobTitleId = jtTeamLead.Id, BranchId = branch.Id,
            Gender = Gender.Male, MaritalStatus = MaritalStatus.Married,
            Phone = "+962790000102", Email = "ayman@pulsehr.jo",
            IsSscExempt = false,
        };
        var shaban = new Employee
        {
            EmployeeCode = "EMP-103",
            FirstNameAr = "شعبان", LastNameAr = "الحوامدة",
            FirstNameEn = "Shaban", LastNameEn = "Al-Hawamdeh",
            SscNumber = "112345103",
            HireDate = new DateOnly(2021, 6, 1), Status = EmployeeStatus.Active,
            DepartmentId = deptHr.Id, JobTitleId = jtHrMgr.Id, BranchId = branch.Id,
            Gender = Gender.Male, MaritalStatus = MaritalStatus.Single,
            Phone = "+962790000103", Email = "shaban@pulsehr.jo",
            IsSscExempt = false,
        };
        var mohammed = new Employee
        {
            EmployeeCode = "EMP-104",
            FirstNameAr = "محمد", LastNameAr = "الخطيب",
            FirstNameEn = "Mohammed", LastNameEn = "Al-Khatib",
            SscNumber = "112345104",
            HireDate = new DateOnly(2024, 9, 1), Status = EmployeeStatus.Active,
            DepartmentId = deptIt.Id, JobTitleId = jtDev.Id, BranchId = branch.Id,
            Gender = Gender.Male, MaritalStatus = MaritalStatus.Single,
            Phone = "+962790000104", Email = "mohammed@pulsehr.jo",
            IsSscExempt = false,
        };
        db.Employees.AddRange(duaa, ayman, shaban, mohammed);
        await db.SaveChangesAsync();

        // Wire up the manager hierarchy after the IDs are stable
        ayman.ManagerId = duaa.Id;
        shaban.ManagerId = duaa.Id;
        mohammed.ManagerId = ayman.Id;
        await db.SaveChangesAsync();

        // Contracts + salary structures
        var people = new (Employee emp, decimal salary)[]
        {
            (duaa,     2500m),
            (ayman,    1800m),
            (shaban,   1500m),
            (mohammed, 900m),
        };
        foreach (var (emp, salary) in people)
        {
            db.Contracts.Add(new Contract
            {
                EmployeeId = emp.Id,
                Type = ContractType.Unlimited,
                StartDate = emp.HireDate,
                IsActive = true,
            });
            db.SalaryStructures.Add(new SalaryStructure
            {
                EmployeeId = emp.Id,
                BasicSalary = salary,
                SscDeclaredSalary = salary,
                EffectiveFrom = emp.HireDate,
                IsCurrent = true,
            });
            // Annual + sick balances for 2026
            foreach (var lt in new[] { ltAnnual, ltSick })
            {
                var yearsOfService = (new DateOnly(2026, 1, 1).DayNumber - emp.HireDate.DayNumber) / 365;
                decimal entitled = lt.Code == "ANNUAL" ? (yearsOfService >= 5 ? 21m : 14m) : 14m;
                db.LeaveBalances.Add(new LeaveBalance
                {
                    EmployeeId = emp.Id,
                    LeaveTypeId = lt.Id,
                    Year = 2026,
                    EntitledHours = entitled * 8m,
                    UsedHours = 0m,
                });
            }
        }
        await db.SaveChangesAsync();

        // 4 AppUsers with the right roles. Passwords are dev-known; changeable through /users on prod.
        var users = new (string username, string password, string role, Employee emp)[]
        {
            ("duaa",     "Duaa@123",     "SuperAdmin",    duaa),
            ("ayman",    "Ayman@123",    "ReadOnlyAdmin", ayman),
            ("shaban",   "Shaban@123",   "ReadOnlyAdmin", shaban),
            ("mohammed", "Mohammed@123", "Employee",      mohammed),
        };
        foreach (var (username, password, role, emp) in users)
        {
            db.AppUsers.Add(new AppUser
            {
                Id = Guid.NewGuid(),
                Username = username,
                Email = emp.Email!,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                Role = role,
                EmployeeId = emp.Id,
                IsActive = true,
            });
        }
        await db.SaveChangesAsync();
    }
}
