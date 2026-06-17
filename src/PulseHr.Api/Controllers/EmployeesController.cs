using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Localization;
using PulseHr.Api.Middleware;
using PulseHr.Api.Resources;
using PulseHr.Application.Leaves.Services;
using PulseHr.Application.Payroll.Services;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/employees")]
[Authorize]
public class EmployeesController(PulseHrDbContext db, IStringLocalizer<SharedResources> loc, LeaveBalanceService leaveSvc, SscCalculationService sscSvc) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? q,
        [FromQuery] Guid? departmentId,
        [FromQuery] EmployeeStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var query = db.Employees
            .Include(e => e.Department)
            .Include(e => e.JobTitle)
            .Include(e => e.Branch)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(e =>
                e.FirstNameEn.Contains(q) || e.LastNameEn.Contains(q) ||
                e.FirstNameAr.Contains(q) || e.LastNameAr.Contains(q) ||
                (e.NationalId != null && e.NationalId.Contains(q)) || e.EmployeeCode.Contains(q));

        if (departmentId.HasValue)
            query = query.Where(e => e.DepartmentId == departmentId);

        if (status.HasValue)
            query = query.Where(e => e.Status == status);

        var total = await query.CountAsync();
        var employees = await query
            .OrderBy(e => e.FirstNameEn)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var items = employees.Select(e => new
        {
            e.Id, e.EmployeeCode,
            e.FirstNameAr, e.LastNameAr, e.FirstNameEn, e.LastNameEn,
            displayName = LanguageExtensions.Localized(
                $"{e.FirstNameAr} {e.LastNameAr}", $"{e.FirstNameEn} {e.LastNameEn}"),
            e.NationalId, e.Email, e.Phone, e.HireDate, e.Status, e.IsSscExempt,
            Department = e.Department == null ? null : new
            {
                e.Department.Id,
                name = LanguageExtensions.Localized(e.Department.NameAr, e.Department.NameEn)
            },
            JobTitle = e.JobTitle == null ? null : new
            {
                e.JobTitle.Id,
                name = LanguageExtensions.Localized(e.JobTitle.NameAr, e.JobTitle.NameEn)
            },
            Branch = e.Branch == null ? null : new
            {
                e.Branch.Id,
                name = LanguageExtensions.Localized(e.Branch.NameAr, e.Branch.NameEn)
            }
        });

        return Ok(new { total, page, pageSize, items });
    }

    /// <summary>
    /// Self-service: full profile of the current user (mobile app).
    /// </summary>
    [HttpGet("me")]
    public async Task<IActionResult> GetMe()
    {
        var employeeId = await User.GetEmployeeIdAsync(db);
        if (employeeId == null) return Forbid();
        return await Get(employeeId.Value);
    }

    /// <summary>Self-service: own payslip history.</summary>
    [HttpGet("me/payslip-history")]
    public async Task<IActionResult> GetMyPayslipHistory()
    {
        var employeeId = await User.GetEmployeeIdAsync(db);
        if (employeeId == null) return Forbid();
        return await PayslipHistory(employeeId.Value);
    }

    /// <summary>Self-service: own bonus / deduction list (read-only for employee).</summary>
    [HttpGet("me/adjustments")]
    public async Task<IActionResult> GetMyAdjustments()
    {
        var employeeId = await User.GetEmployeeIdAsync(db);
        if (employeeId == null) return Forbid();
        return await GetAdjustments(employeeId.Value);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var employee = await db.Employees
            .Include(e => e.Department)
            .Include(e => e.JobTitle)
            .Include(e => e.Branch)
            .Include(e => e.Manager)
            .Include(e => e.Contracts)
            .Include(e => e.SalaryStructures).ThenInclude(s => s.Allowances)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (employee == null) return NotFound(new { error = loc["EmployeeNotFound"].Value });

        return Ok(new
        {
            employee.Id, employee.EmployeeCode,
            employee.FirstNameAr, employee.LastNameAr, employee.FirstNameEn, employee.LastNameEn,
            displayName = LanguageExtensions.Localized(
                $"{employee.FirstNameAr} {employee.LastNameAr}",
                $"{employee.FirstNameEn} {employee.LastNameEn}"),
            employee.NationalId, employee.SscNumber, employee.BirthDate,
            employee.Gender, employee.MaritalStatus, employee.Phone, employee.Email,
            employee.PhotoUrl, employee.HireDate, employee.TerminationDate,
            employee.Status, employee.IsSscExempt,
            employee.IsSpouseWorking,
            employee.AddressLine, employee.City,
            employee.EmergencyContactName, employee.EmergencyContactPhone,
            employee.BankName, employee.BankIban,
            employee.NationalIdExpiry, employee.PassportNumber, employee.PassportExpiry,
            employee.ManagerId,
            Department = employee.Department == null ? null : new
            {
                employee.Department.Id,
                name = LanguageExtensions.Localized(employee.Department.NameAr, employee.Department.NameEn)
            },
            JobTitle = employee.JobTitle == null ? null : new
            {
                employee.JobTitle.Id,
                name = LanguageExtensions.Localized(employee.JobTitle.NameAr, employee.JobTitle.NameEn)
            },
            Branch = employee.Branch == null ? null : new
            {
                employee.Branch.Id,
                name = LanguageExtensions.Localized(employee.Branch.NameAr, employee.Branch.NameEn)
            },
            Manager = employee.Manager == null ? null : new
            {
                employee.Manager.Id,
                displayName = LanguageExtensions.Localized(
                    $"{employee.Manager.FirstNameAr} {employee.Manager.LastNameAr}",
                    $"{employee.Manager.FirstNameEn} {employee.Manager.LastNameEn}")
            },
            Contracts = employee.Contracts,
            SalaryStructures = employee.SalaryStructures
        });
    }

    [HttpPost]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> Create([FromBody] CreateEmployeeRequest req)
    {
        if (!string.IsNullOrWhiteSpace(req.NationalId)
            && await db.Employees.AnyAsync(e => e.NationalId == req.NationalId))
            return Conflict(new { error = loc["NationalIdExists"].Value });

        // Branch is required at the data layer (geofencing, etc.) but the admin
        // form no longer asks for it. Default to the org's first branch when
        // the client doesn't send one.
        var resolvedBranchId = req.BranchId
            ?? await db.Branches.OrderBy(b => b.Id).Select(b => (Guid?)b.Id).FirstOrDefaultAsync();
        if (resolvedBranchId == null)
            return BadRequest(new { error = "NoBranchConfigured" });

        var employee = new Employee
        {
            Id = Guid.NewGuid(),
            EmployeeCode = req.EmployeeCode,
            FirstNameAr = req.FirstNameAr,
            LastNameAr = req.LastNameAr,
            FirstNameEn = req.FirstNameEn,
            LastNameEn = req.LastNameEn,
            NationalId = req.NationalId,
            SscNumber = req.SscNumber,
            BirthDate = req.BirthDate,
            Gender = req.Gender,
            MaritalStatus = req.MaritalStatus,
            IsSpouseWorking = req.IsSpouseWorking,
            AddressLine = req.AddressLine,
            City = req.City,
            EmergencyContactName = req.EmergencyContactName,
            EmergencyContactPhone = req.EmergencyContactPhone,
            BankName = req.BankName,
            BankIban = req.BankIban,
            NationalIdExpiry = req.NationalIdExpiry,
            PassportNumber = req.PassportNumber,
            PassportExpiry = req.PassportExpiry,
            Phone = req.Phone,
            Email = req.Email,
            DepartmentId = req.DepartmentId,
            JobTitleId = req.JobTitleId,
            BranchId = resolvedBranchId,
            ManagerId = req.ManagerId,
            HireDate = req.HireDate,
            IsSscExempt = req.IsSscExempt,
            Status = EmployeeStatus.Active
        };

        db.Employees.Add(employee);
        await db.SaveChangesAsync();

        // Auto-instantiate active onboarding templates for the new hire
        var templates = await db.OnboardingItemTemplates
            .Where(t => t.IsActive)
            .OrderBy(t => t.SortOrder)
            .ToListAsync();
        foreach (var tpl in templates)
        {
            db.EmployeeOnboardingItems.Add(new EmployeeOnboardingItem
            {
                EmployeeId = employee.Id,
                TemplateId = tpl.Id,
                TitleAr = tpl.TitleAr,
                TitleEn = tpl.TitleEn,
                DueOn = tpl.DueWithinDays.HasValue
                    ? employee.HireDate.AddDays(tpl.DueWithinDays.Value)
                    : null,
            });
        }
        if (templates.Any()) await db.SaveChangesAsync();

        // Auto-initialize leave balances for the current year. Mirrors the seeder
        // and the manual POST /leaves/balance/initialize/{employeeId} endpoint —
        // without this every new hire shows 0 days on the mobile app until HR
        // remembers to call the initialize endpoint manually. Filtered to the
        // active leave-type allowlist so legacy codes (MARRIAGE/HAJJ/UNPAID)
        // don't get balances anymore.
        var currentYear = DateTime.UtcNow.Year;
        var activeCodes = new HashSet<string> { "ANNUAL", "SICK", "PATERNITY", "MATERNITY", "BEREAVEMENT" };
        var leaveTypes = (await db.LeaveTypes.ToListAsync())
            .Where(t => activeCodes.Contains(t.Code))
            .ToList();
        var annualEntitlement = leaveSvc.GetAnnualEntitlement(employee.HireDate, currentYear);
        foreach (var lt in leaveTypes)
        {
            var entitled = lt.Code switch
            {
                "ANNUAL" => (decimal)annualEntitlement,
                _ => (decimal)lt.MaxDays,
            };
            db.LeaveBalances.Add(new LeaveBalance
            {
                EmployeeId = employee.Id,
                LeaveTypeId = lt.Id,
                Year = currentYear,
                EntitledHours = entitled * 8m,
                UsedHours = 0m,
            });
        }
        if (leaveTypes.Any()) await db.SaveChangesAsync();

        return CreatedAtAction(nameof(Get), new { id = employee.Id }, new { employee.Id });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEmployeeRequest req)
    {
        var employee = await db.Employees.FindAsync(id);
        if (employee == null) return NotFound(new { error = loc["EmployeeNotFound"].Value });

        // National ID — only update if it changed AND no other employee owns it.
        if (!string.IsNullOrWhiteSpace(req.NationalId) && req.NationalId != employee.NationalId)
        {
            if (await db.Employees.AnyAsync(e => e.Id != id && e.NationalId == req.NationalId))
                return Conflict(new { error = loc["NationalIdExists"].Value });
            employee.NationalId = req.NationalId;
        }

        employee.FirstNameAr = req.FirstNameAr;
        employee.LastNameAr = req.LastNameAr;
        employee.FirstNameEn = req.FirstNameEn;
        employee.LastNameEn = req.LastNameEn;
        employee.MaritalStatus = req.MaritalStatus;
        employee.IsSpouseWorking = req.IsSpouseWorking;
        employee.AddressLine = req.AddressLine;
        employee.City = req.City;
        employee.EmergencyContactName = req.EmergencyContactName;
        employee.EmergencyContactPhone = req.EmergencyContactPhone;
        employee.BankName = req.BankName;
        employee.BankIban = req.BankIban;
        employee.NationalIdExpiry = req.NationalIdExpiry;
        employee.PassportNumber = req.PassportNumber;
        employee.PassportExpiry = req.PassportExpiry;
        employee.Phone = req.Phone;
        employee.Email = req.Email;
        employee.DepartmentId = req.DepartmentId;
        employee.JobTitleId = req.JobTitleId;
        employee.BranchId = req.BranchId;
        // Self-loop guard — an employee can't manage themselves.
        employee.ManagerId = req.ManagerId == id ? null : req.ManagerId;
        // Hire date — admins can correct it when a record was entered with the wrong date.
        if (req.HireDate.HasValue) employee.HireDate = req.HireDate.Value;
        employee.Status = req.Status;
        employee.IsSscExempt = req.IsSscExempt;
        employee.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:guid}/contracts")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> AddContract(Guid id, [FromBody] AddContractRequest req)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == id))
            return NotFound(new { error = loc["EmployeeNotFound"].Value });

        await db.Contracts.Where(c => c.EmployeeId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false));

        var contract = new Contract
        {
            EmployeeId = id,
            Type = req.Type,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            ProbationEnd = req.ProbationEnd,
            IsActive = true
        };
        db.Contracts.Add(contract);
        await db.SaveChangesAsync();
        return Created($"/api/v1/employees/{id}/contracts/{contract.Id}", new { contract.Id });
    }

    [HttpPost("{id:guid}/salary")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> AddSalary(Guid id, [FromBody] AddSalaryRequest req)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == id))
            return NotFound(new { error = loc["EmployeeNotFound"].Value });

        await db.SalaryStructures.Where(s => s.EmployeeId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsCurrent, false));

        var salary = new SalaryStructure
        {
            EmployeeId = id,
            BasicSalary = req.BasicSalary,
            SscDeclaredSalary = req.SscDeclaredSalary,
            EffectiveFrom = req.EffectiveFrom,
            IsCurrent = true,
            Allowances = req.Allowances.Select(a => new Allowance
            {
                Type = a.Type,
                NameAr = a.NameAr,
                NameEn = a.NameEn,
                Amount = a.Amount,
                IsSscSubject = a.IsSscSubject,
                IsTaxSubject = a.IsTaxSubject
            }).ToList()
        };
        db.SalaryStructures.Add(salary);
        await db.SaveChangesAsync();
        return Created($"/api/v1/employees/{id}/salary/{salary.Id}", new { salary.Id });
    }

    /// <summary>
    /// Returns a calculated payslip for every month from the employee's hire date to today.
    ///
    /// Jordan SSC rule: the SSC base is the salary *declared to SSC* at the start of the year
    /// (or at hire date if hired mid-year). A mid-year salary change does NOT change the SSC
    /// base until the employer re-declares at the start of the following year.
    ///
    /// The algorithm:
    ///   For year Y → find the first salary structure effective on or before 1 Jan Y.
    ///   If none exists (hired after Jan 1), use the earliest structure (hire salary).
    ///   That salary's basicSalary is the SSC-declared amount for the whole year.
    /// </summary>
    [HttpGet("{id:guid}/payslip-history")]
    public async Task<IActionResult> PayslipHistory(Guid id)
    {
        var employee = await db.Employees
            .Include(e => e.Department)
            .Include(e => e.SalaryStructures)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (employee == null) return NotFound(new { error = loc["EmployeeNotFound"].Value });

        var structures = employee.SalaryStructures
            .OrderBy(s => s.EffectiveFrom)
            .ToList();

        if (!structures.Any())
            return Ok(new { employee = new { employee.Id, employee.FirstNameEn, employee.LastNameEn, employee.EmployeeCode, employee.HireDate }, payslips = Array.Empty<object>() });

        var allBrackets  = await db.TaxBrackets.OrderBy(b => b.EffectiveYear).ThenBy(b => b.SortOrder).ToListAsync();
        var allExemptions = await db.TaxExemptions.ToListAsync();
        var allSsc        = await db.SscSettings.ToListAsync();

        var payslips = new List<object>();
        var today    = DateOnly.FromDateTime(DateTime.Today);
        // Only generate the current month onward. Historical months are intentionally
        // *not* synthesized here — anything before this month should only appear if it
        // came from a real PayrollRun (which itself is created manually by HR).
        var cursor   = new DateOnly(today.Year, today.Month, 1);
        var ceiling  = new DateOnly(today.Year, today.Month, 1);

        while (cursor <= ceiling)
        {
            int yr = cursor.Year, mo = cursor.Month;

            // Active salary for this month: latest structure whose effectiveFrom <= last day of month
            var monthEnd = new DateOnly(yr, mo, DateTime.DaysInMonth(yr, mo));
            var activeSalary = structures
                .Where(s => s.EffectiveFrom <= monthEnd)
                .OrderByDescending(s => s.EffectiveFrom)
                .FirstOrDefault();

            if (activeSalary == null) { cursor = cursor.AddMonths(1); continue; }

            // Gross — prorate only for the hire month
            int totalDays  = DateTime.DaysInMonth(yr, mo);
            int workedDays = totalDays;
            bool partial   = false;

            if (yr == employee.HireDate.Year && mo == employee.HireDate.Month)
            {
                workedDays = totalDays - employee.HireDate.Day + 1;
                partial    = workedDays < totalDays;
            }

            var grossMonthly = partial
                ? Math.Round(activeSalary.BasicSalary * workedDays / totalDays, 3, MidpointRounding.AwayFromZero)
                : activeSalary.BasicSalary;

            // SSC declared salary: look for the latest explicit SscDeclaredSalary up to Jan 1 of this year.
            // Null entries mean "no change to SSC declaration" — skip them and keep looking back.
            // Fall back to the basic salary of the structure active at year-start if none was ever set.
            var yearStart = new DateOnly(yr, 1, 1);
            var explicitDeclaration = structures
                .Where(s => s.EffectiveFrom <= yearStart && s.SscDeclaredSalary.HasValue)
                .OrderByDescending(s => s.EffectiveFrom)
                .FirstOrDefault();

            decimal declaredSalary;
            if (explicitDeclaration != null)
            {
                declaredSalary = explicitDeclaration.SscDeclaredSalary!.Value;
            }
            else
            {
                // No explicit declaration yet (e.g. employee hired after Jan 1 and no SSC re-declaration)
                // → use the hire/first salary as the SSC base for this year
                var yearStartOrFirst = structures
                    .Where(s => s.EffectiveFrom <= yearStart)
                    .OrderByDescending(s => s.EffectiveFrom)
                    .FirstOrDefault()
                    ?? structures.First();
                declaredSalary = yearStartOrFirst.BasicSalary;
            }

            var sscSettings = allSsc.FirstOrDefault(s => s.EffectiveYear == yr)
                ?? allSsc.OrderByDescending(s => s.EffectiveYear).First();

            var sscResult    = sscSvc.CalculateProrated(declaredSalary, sscSettings.EmployeeRate,
                                   sscSettings.EmployerRate, sscSettings.MonthlyCapJod, workedDays, totalDays);
            var sscBase      = sscResult.SscBase;
            var sscCapApplied = sscResult.CapApplied;
            var sscEmployee  = sscResult.EmployeeShare;
            var sscEmployer  = sscResult.EmployerShare;

            // Tax: annualize on FULL monthly rate (not prorated), using the year's brackets
            var brackets  = allBrackets.Where(b => b.EffectiveYear == yr).OrderBy(b => b.SortOrder).ToList();
            if (!brackets.Any())
                brackets = allBrackets.Where(b => b.EffectiveYear == allBrackets.Max(x => x.EffectiveYear)).OrderBy(b => b.SortOrder).ToList();

            // Married + spouse not working → claim the family exemption (JOD 18,000).
            // Single OR Married + spouse working → claim the individual exemption (JOD 9,000).
            var exemptionRow = allExemptions.FirstOrDefault(e => e.EffectiveYear == yr)
                             ?? allExemptions.OrderByDescending(e => e.EffectiveYear).First();
            var useFamily = employee.MaritalStatus == MaritalStatus.Married && !employee.IsSpouseWorking;
            decimal exemption = useFamily
                ? (exemptionRow.FamilyAmount ?? exemptionRow.IndividualAmount * 2m)
                : exemptionRow.IndividualAmount;

            var annualTaxable = Math.Max(0m, activeSalary.BasicSalary * 12 - exemption);
            decimal annualTax = 0m;
            foreach (var b in brackets)
            {
                if (annualTaxable <= b.LowerBound) break;
                var upper    = b.UpperBound ?? annualTaxable;
                var inBracket = Math.Min(annualTaxable, upper) - b.LowerBound;
                if (inBracket > 0m) annualTax += inBracket * b.Rate;
            }
            var monthlyTax = Math.Round(annualTax / 12m, 3, MidpointRounding.AwayFromZero);
            if (partial) monthlyTax = Math.Round(monthlyTax * workedDays / totalDays, 3, MidpointRounding.AwayFromZero);

            var netSalary = Math.Round(grossMonthly - sscEmployee - monthlyTax, 3, MidpointRounding.AwayFromZero);

            payslips.Add(new
            {
                year        = yr,
                month       = mo,
                isPartial   = partial,
                daysWorked  = workedDays,
                daysInMonth = totalDays,
                grossSalary = grossMonthly,
                // SSC declared ≠ gross when there was a mid-year salary change
                declaredSscSalary = partial
                    ? Math.Round(declaredSalary * workedDays / totalDays, 3, MidpointRounding.AwayFromZero)
                    : declaredSalary,
                sscFrozen   = declaredSalary < activeSalary.BasicSalary,   // true Jul–Dec 2025
                sscBase,
                sscCapApplied,
                sscEmployeeShare = sscEmployee,
                sscEmployerShare = sscEmployer,
                incomeTax   = monthlyTax,
                netSalary,
            });

            cursor = cursor.AddMonths(1);
        }

        return Ok(new
        {
            employee = new
            {
                employee.Id,
                employee.FirstNameEn, employee.LastNameEn, employee.FirstNameAr, employee.LastNameAr,
                employee.EmployeeCode, employee.HireDate, employee.NationalId,
                Department = employee.Department == null ? null : new { employee.Department.Id, name = LanguageExtensions.Localized(employee.Department.NameAr, employee.Department.NameEn) }
            },
            payslips
        });
    }

    [HttpGet("{id:guid}/adjustments")]
    public async Task<IActionResult> GetAdjustments(Guid id)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == id))
            return NotFound(new { error = loc["EmployeeNotFound"].Value });

        var adjustments = await db.EmployeeAdjustments
            .Where(a => a.EmployeeId == id)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.Id, a.Type, a.NameAr, a.NameEn, a.Amount,
                a.ApplicableMonth, a.ApplicableYear, a.IsRecurring, a.Notes, a.CreatedAt
            })
            .ToListAsync();

        return Ok(adjustments);
    }

    [HttpPost("{id:guid}/adjustments")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> AddAdjustment(Guid id, [FromBody] AddAdjustmentRequest req)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == id))
            return NotFound(new { error = loc["EmployeeNotFound"].Value });

        var adjustment = new EmployeeAdjustment
        {
            EmployeeId = id,
            Type = req.Type,
            NameAr = req.NameAr,
            NameEn = req.NameEn,
            Amount = req.Amount,
            ApplicableMonth = req.IsRecurring ? null : req.ApplicableMonth,
            ApplicableYear = req.IsRecurring ? null : req.ApplicableYear,
            IsRecurring = req.IsRecurring,
            Notes = req.Notes
        };

        db.EmployeeAdjustments.Add(adjustment);

        // If this is a daily-attendance deduction, also record an attendance credit so the
        // monthly view can subtract those minutes from the cumulative total.
        if (req.AttendanceDate is { } credDate && req.AttendanceMinutes is { } credMin && credMin > 0
            && req.Type == AdjustmentType.Deduction)
        {
            db.AttendanceCredits.Add(new AttendanceCredit
            {
                EmployeeId = id,
                Date = credDate,
                Minutes = credMin,
                Mode = "salary",
            });
        }

        await db.SaveChangesAsync();

        return Created($"/api/v1/employees/{id}/adjustments/{adjustment.Id}", new
        {
            adjustment.Id, adjustment.Type, adjustment.NameAr, adjustment.NameEn,
            adjustment.Amount, adjustment.ApplicableMonth, adjustment.ApplicableYear,
            adjustment.IsRecurring, adjustment.Notes, adjustment.CreatedAt
        });
    }

    [HttpDelete("{id:guid}/adjustments/{adjId:guid}")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> DeleteAdjustment(Guid id, Guid adjId)
    {
        var adjustment = await db.EmployeeAdjustments
            .FirstOrDefaultAsync(a => a.Id == adjId && a.EmployeeId == id);

        if (adjustment == null) return NotFound();

        db.EmployeeAdjustments.Remove(adjustment);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("departments")]
    public async Task<IActionResult> GetDepartments()
    {
        var depts = await db.Departments
            .Include(d => d.JobTitles)
            .OrderBy(d => d.NameEn)
            .ToListAsync();

        return Ok(depts.Select(d => new
        {
            d.Id,
            name = LanguageExtensions.Localized(d.NameAr, d.NameEn),
            d.NameAr, d.NameEn,
            d.WorkDays,
            d.WorkStartTime,
            d.WorkEndTime,
            JobTitles = d.JobTitles.Select(j => new
            {
                j.Id,
                name = LanguageExtensions.Localized(j.NameAr, j.NameEn),
                j.NameAr, j.NameEn
            })
        }));
    }

    [HttpGet("branches")]
    public async Task<IActionResult> GetBranches()
    {
        var branches = await db.Branches.Where(b => b.IsActive).OrderBy(b => b.NameEn).ToListAsync();
        return Ok(branches.Select(b => new
        {
            b.Id,
            name = LanguageExtensions.Localized(b.NameAr, b.NameEn),
            b.NameAr, b.NameEn,
            b.Latitude, b.Longitude, b.RadiusMeters
        }));
    }

    public record ProvisionedUser(string EmployeeName, string Username, string Email, string Password, string Action);

    /// <summary>
    /// Bulk credential reset. For every Active employee:
    ///   - if they have no AppUser yet → create one ("Employee" role,
    ///     name-based email/username name@pulsejo.com, de-duplicated)
    ///   - if they already have a user → reset its password
    /// Existing users NOT tied to an active employee (e.g. admins) are reset too.
    /// Any user whose username is in the `except` list is left untouched —
    /// defaults to "test" so the QA/demo login keeps its known password.
    ///
    /// New passwords are 8-char alphanumeric with a guaranteed uppercase,
    /// lowercase and digit (ambiguous chars like 0/O/1/l excluded for legibility),
    /// bcrypt-hashed before storage. The plaintext is returned ONCE in the
    /// response (with the username) so the admin can distribute it — nothing
    /// clear-text is persisted.
    /// </summary>
    /// <param name="except">Comma-separated usernames to skip. Default "test".</param>
    [HttpPost("reset-passwords")]
    [Authorize(Roles = "SuperAdmin")]
    public async Task<IActionResult> ResetPasswords([FromQuery] string except = "test")
    {
        var skip = (except ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToLowerInvariant())
            .ToHashSet();

        var result = new List<ProvisionedUser>();

        // 1. Reset every existing user except the skipped ones.
        var users = await db.AppUsers.Include(u => u.Employee).ToListAsync();
        var takenUsernames = users.Select(u => u.Username.ToLowerInvariant()).ToHashSet();
        var takenEmails = users.Select(u => u.Email.ToLowerInvariant()).ToHashSet();

        foreach (var u in users)
        {
            if (skip.Contains(u.Username.ToLowerInvariant())) continue;
            var pwd = GenerateStrongPassword();
            u.PasswordHash = BCrypt.Net.BCrypt.HashPassword(pwd);
            var name = u.Employee != null
                ? LanguageExtensions.Localized($"{u.Employee.FirstNameAr} {u.Employee.LastNameAr}".Trim(), $"{u.Employee.FirstNameEn} {u.Employee.LastNameEn}".Trim())
                : u.Username;
            result.Add(new ProvisionedUser(name, u.Username, u.Email, pwd, "reset"));
        }

        // 2. Provision a user for any active employee still missing one.
        var employeesWithoutUser = await db.Employees
            .Where(e => e.Status == EmployeeStatus.Active && !db.AppUsers.Any(u => u.EmployeeId == e.Id))
            .OrderBy(e => e.FirstNameEn)
            .ToListAsync();

        foreach (var e in employeesWithoutUser)
        {
            var first = new string((e.FirstNameEn ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            var last = new string((e.LastNameEn ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            var baseLocal = (first.Length > 0 || last.Length > 0)
                ? string.Join(".", new[] { first, last }.Where(s => s.Length > 0))
                : "emp" + (e.EmployeeCode ?? "").ToLowerInvariant();

            var local = baseLocal;
            var suffix = 1;
            while (takenUsernames.Contains(local) || takenEmails.Contains(local + "@pulsejo.com"))
            {
                local = baseLocal + suffix;
                suffix++;
            }
            takenUsernames.Add(local);
            takenEmails.Add(local + "@pulsejo.com");

            var pwd = GenerateStrongPassword();
            var email = local + "@pulsejo.com";
            db.AppUsers.Add(new AppUser
            {
                Id = Guid.NewGuid(),
                EmployeeId = e.Id,
                Username = local,
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(pwd),
                Role = "Employee",
                IsActive = true,
            });
            result.Add(new ProvisionedUser(
                LanguageExtensions.Localized($"{e.FirstNameAr} {e.LastNameAr}".Trim(), $"{e.FirstNameEn} {e.LastNameEn}".Trim()),
                local, email, pwd, "created"));
        }

        await db.SaveChangesAsync();
        return Ok(new { count = result.Count, skipped = skip.ToArray(), users = result });
    }

    /// <summary>8-char password: letters + digits, guaranteed ≥1 uppercase,
    /// ≥1 lowercase, ≥1 digit. Ambiguous glyphs (0/O, 1/l/I) omitted.</summary>
    private static string GenerateStrongPassword(int length = 8)
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnpqrstuvwxyz";
        const string digits = "23456789";
        const string all = upper + lower + digits;

        var chars = new char[length];
        chars[0] = upper[Random.Shared.Next(upper.Length)];
        chars[1] = lower[Random.Shared.Next(lower.Length)];
        chars[2] = digits[Random.Shared.Next(digits.Length)];
        for (var i = 3; i < length; i++) chars[i] = all[Random.Shared.Next(all.Length)];
        // Fisher–Yates shuffle so the guaranteed chars aren't always in front.
        for (var i = length - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars);
    }
}

// Request DTOs
public record CreateEmployeeRequest(
    string EmployeeCode, string FirstNameAr, string LastNameAr,
    string FirstNameEn, string LastNameEn, string? NationalId,
    string? SscNumber, DateOnly? BirthDate, Gender? Gender,
    PulseHr.Domain.Enums.MaritalStatus? MaritalStatus, bool IsSpouseWorking,
    string? Phone, string? Email,
    string? AddressLine, string? City,
    string? EmergencyContactName, string? EmergencyContactPhone,
    string? BankName, string? BankIban,
    DateOnly? NationalIdExpiry, string? PassportNumber, DateOnly? PassportExpiry,
    Guid? DepartmentId, Guid? JobTitleId, Guid? BranchId, Guid? ManagerId,
    DateOnly HireDate, bool IsSscExempt);

public record UpdateEmployeeRequest(
    string FirstNameAr, string LastNameAr, string FirstNameEn, string LastNameEn,
    string? NationalId,
    PulseHr.Domain.Enums.MaritalStatus? MaritalStatus, bool IsSpouseWorking,
    string? Phone, string? Email,
    string? AddressLine, string? City,
    string? EmergencyContactName, string? EmergencyContactPhone,
    string? BankName, string? BankIban,
    DateOnly? NationalIdExpiry, string? PassportNumber, DateOnly? PassportExpiry,
    Guid? DepartmentId, Guid? JobTitleId, Guid? BranchId,
    Guid? ManagerId, DateOnly? HireDate, EmployeeStatus Status, bool IsSscExempt);

public record AddContractRequest(
    ContractType Type, DateOnly StartDate, DateOnly? EndDate, DateOnly? ProbationEnd);

public record AddSalaryRequest(
    decimal BasicSalary,
    decimal? SscDeclaredSalary,   // null = no change to SSC declaration (keep previous value)
    DateOnly EffectiveFrom,
    List<AllowanceRequest> Allowances);

public record AllowanceRequest(
    AllowanceType Type, string NameAr, string NameEn, decimal Amount,
    bool IsSscSubject, bool IsTaxSubject);

public record AddAdjustmentRequest(
    AdjustmentType Type, string NameAr, string NameEn, decimal Amount,
    int? ApplicableMonth, int? ApplicableYear, bool IsRecurring, string? Notes,
    DateOnly? AttendanceDate, int? AttendanceMinutes);

