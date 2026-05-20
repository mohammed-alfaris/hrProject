using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Localization;
using PulseHr.Api.Resources;
using PulseHr.Application.Payroll.Services;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/payroll")]
[Authorize(Roles = "SuperAdmin,HRAdmin")]
public class PayrollController(PulseHrDbContext db, SscCalculationService ssc, IncomeTaxService taxSvc,
    IStringLocalizer<SharedResources> loc,
    PulseHr.Application.Notifications.INotificationService notify) : ControllerBase
{
    [HttpGet("runs")]
    public async Task<IActionResult> ListRuns([FromQuery] int? year, [FromQuery] int page = 1, [FromQuery] int pageSize = 24)
    {
        var query = db.PayrollRuns.AsQueryable();
        if (year.HasValue) query = query.Where(r => r.Year == year);

        var total = await query.CountAsync();
        var runs = await query
            .OrderByDescending(r => r.Year).ThenByDescending(r => r.Month)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new
            {
                r.Id, r.Month, r.Year, r.RunDate, r.Status,
                r.TotalGross, r.TotalSscEmployee, r.TotalSscEmployer, r.TotalTax, r.TotalNet,
                EntryCount = r.Entries.Count
            })
            .ToListAsync();

        return Ok(new { total, page, pageSize, runs });
    }

    [HttpPost("runs")]
    public async Task<IActionResult> CreateRun([FromBody] CreatePayrollRunRequest req)
    {
        if (req.Month < 1 || req.Month > 12 || req.Year < 2020 || req.Year > 2100)
            return BadRequest(new { error = loc["InvalidMonthYear"].Value });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var requested = new DateOnly(req.Year, req.Month, 1);
        var maxAllowed = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
        if (requested > maxAllowed)
            return BadRequest(new { error = loc["FutureMonthNotAllowed"].Value });

        if (await db.PayrollRuns.AnyAsync(r => r.Month == req.Month && r.Year == req.Year))
            return Conflict(new { error = loc["PayrollRunExists"].Value });

        var creatorId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var sscSettings = await db.SscSettings
            .Where(s => s.EffectiveYear <= req.Year && s.IsActive)
            .OrderByDescending(s => s.EffectiveYear)
            .FirstOrDefaultAsync();
        if (sscSettings is null)
            return UnprocessableEntity(new { error = loc["SscSettingsNotFound"].Value });

        var yearBrackets = (await db.TaxBrackets
            .Where(t => t.EffectiveYear <= req.Year)
            .OrderByDescending(t => t.EffectiveYear).ThenBy(t => t.SortOrder)
            .ToListAsync())
            .GroupBy(t => t.EffectiveYear)
            .OrderByDescending(g => g.Key)
            .FirstOrDefault()?.ToList() ?? [];
        if (yearBrackets.Count == 0)
            return UnprocessableEntity(new { error = loc["TaxBracketsNotFound"].Value });

        var exemptionRow = await db.TaxExemptions
            .Where(e => e.EffectiveYear <= req.Year)
            .OrderByDescending(e => e.EffectiveYear)
            .Select(e => new { e.IndividualAmount, e.FamilyAmount })
            .FirstOrDefaultAsync();
        if (exemptionRow is null)
            return UnprocessableEntity(new { error = loc["TaxExemptionNotFound"].Value });
        var individualExemption = exemptionRow.IndividualAmount;
        var familyExemption = exemptionRow.FamilyAmount ?? individualExemption * 2m;

        var employees = await db.Employees
            .Where(e => e.Status == EmployeeStatus.Active)
            .Include(e => e.SalaryStructures).ThenInclude(s => s.Allowances)
            .ToListAsync();

        var adjustments = await db.EmployeeAdjustments
            .Where(a => a.IsRecurring ||
                        (a.ApplicableMonth == req.Month && a.ApplicableYear == req.Year))
            .ToListAsync();

        var run = new PayrollRun
        {
            Month = req.Month,
            Year = req.Year,
            RunDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = PayrollRunStatus.Draft,
            CreatedBy = creatorId
        };

        var bracketDtos = yearBrackets.Select(b => new TaxBracketDto(b.LowerBound, b.UpperBound, b.Rate));
        var skippedEmployeeIds = new List<Guid>();

        foreach (var emp in employees)
        {
            var salary = emp.SalaryStructures.FirstOrDefault(s => s.IsCurrent);
            if (salary == null) { skippedEmployeeIds.Add(emp.Id); continue; }

            var basic = salary.BasicSalary;
            var allowances = salary.Allowances.Sum(a => a.Amount);

            var empAdjustments = adjustments.Where(a => a.EmployeeId == emp.Id).ToList();
            var totalBonuses = empAdjustments
                .Where(a => a.Type == AdjustmentType.Bonus)
                .Sum(a => a.Amount);
            var totalDeductions = empAdjustments
                .Where(a => a.Type == AdjustmentType.Deduction)
                .Sum(a => a.Amount);

            var gross = basic + allowances + totalBonuses;

            // SSC base: use the declared salary (look back through history for the most recent non-null declaration)
            var sscDeclared = emp.SalaryStructures
                .Where(s => s.SscDeclaredSalary.HasValue)
                .OrderByDescending(s => s.EffectiveFrom)
                .Select(s => s.SscDeclaredSalary)
                .FirstOrDefault();
            var sscBase = sscDeclared ?? basic;

            var sscResult = emp.IsSscExempt
                ? new SscResult(0, 0, 0, false)
                : ssc.Calculate(sscBase, sscSettings.EmployeeRate, sscSettings.EmployerRate, sscSettings.MonthlyCapJod);

            // Married + spouse not working → family exemption (JOD 18,000).
            // Single OR Married + spouse working → individual exemption (JOD 9,000).
            var empExemption = (emp.MaritalStatus == MaritalStatus.Married && !emp.IsSpouseWorking)
                ? familyExemption
                : individualExemption;
            var monthlyTax = taxSvc.CalculateMonthly(gross, bracketDtos, empExemption);
            var net = gross - sscResult.EmployeeShare - monthlyTax - totalDeductions;

            run.Entries.Add(new PayrollEntry
            {
                EmployeeId = emp.Id,
                BasicSalary = basic,
                TotalAllowances = allowances,
                GrossSalary = gross,
                SscBase = sscResult.SscBase,
                SscEmployeeShare = sscResult.EmployeeShare,
                SscEmployerShare = sscResult.EmployerShare,
                TaxableIncome = Math.Max(0m, gross * 12 - empExemption),
                IncomeTaxMonthly = monthlyTax,
                TotalBonuses = totalBonuses,
                OtherDeductions = totalDeductions,
                NetSalary = net,
                BankAccount = emp.BankIban,
                SscCapApplied = sscResult.CapApplied,
                Status = PayrollEntryStatus.Calculated
            });
        }

        if (run.Entries.Count == 0)
            return UnprocessableEntity(new { error = loc["PayrollRunNoEntries"].Value });

        run.TotalGross = run.Entries.Sum(e => e.GrossSalary);
        run.TotalSscEmployee = run.Entries.Sum(e => e.SscEmployeeShare);
        run.TotalSscEmployer = run.Entries.Sum(e => e.SscEmployerShare);
        run.TotalTax = run.Entries.Sum(e => e.IncomeTaxMonthly);
        run.TotalNet = run.Entries.Sum(e => e.NetSalary);

        db.PayrollRuns.Add(run);
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetRun), new { id = run.Id },
            new { run.Id, run.Status, EntryCount = run.Entries.Count,
                  SkippedCount = skippedEmployeeIds.Count, SkippedEmployeeIds = skippedEmployeeIds });
    }

    [HttpGet("runs/{id:guid}")]
    public async Task<IActionResult> GetRun(Guid id)
    {
        var run = await db.PayrollRuns
            .Where(r => r.Id == id)
            .Select(r => new
            {
                r.Id, r.Month, r.Year, r.RunDate, r.Status, r.PaymentStatus, r.PaidOn, r.PaymentNotes,
                r.TotalGross, r.TotalSscEmployee, r.TotalSscEmployer, r.TotalTax, r.TotalNet,
                r.ApprovedBy, r.ApprovedAt, r.CreatedBy, r.CreatedAt,
                EntryCount = r.Entries.Count
            })
            .FirstOrDefaultAsync();

        if (run == null) return NotFound(new { error = loc["PayrollRunNotFound"].Value });
        return Ok(run);
    }

    [HttpGet("runs/{id:guid}/entries")]
    public async Task<IActionResult> GetEntries(Guid id)
    {
        var entries = await db.PayrollEntries
            .Include(e => e.Employee)
            .Where(e => e.PayrollRunId == id)
            .ToListAsync();

        return Ok(entries.Select(e => new
        {
            e.Id, e.EmployeeId,
            e.BasicSalary, e.TotalAllowances, e.TotalBonuses, e.GrossSalary,
            e.SscBase, e.SscEmployeeShare, e.SscEmployerShare, e.SscCapApplied,
            e.TaxableIncome, e.IncomeTaxMonthly, e.OtherDeductions, e.NetSalary,
            e.Status, e.BankAccount,
            employeeName = LanguageExtensions.Localized(
                $"{e.Employee?.FirstNameAr} {e.Employee?.LastNameAr}",
                $"{e.Employee?.FirstNameEn} {e.Employee?.LastNameEn}")
        }));
    }

    [HttpPut("runs/{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id)
    {
        var run = await db.PayrollRuns.FindAsync(id);
        if (run == null) return NotFound(new { error = loc["PayrollRunNotFound"].Value });
        if (run.Status != PayrollRunStatus.Draft && run.Status != PayrollRunStatus.UnderReview)
            return BadRequest(new { error = loc["PayrollRunInvalidStatus"].Value });

        run.Status = PayrollRunStatus.Approved;
        run.ApprovedBy = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        run.ApprovedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        // Broadcast PayrollPosted to every employee in this run, mapped through
        // app_users.EmployeeId → AppUser.Id. Employees without an AppUser row
        // (rare — legacy data) silently drop out.
        var employeeIds = await db.PayrollEntries
            .Where(e => e.PayrollRunId == run.Id)
            .Select(e => e.EmployeeId)
            .ToListAsync();
        var userIds = await db.AppUsers
            .Where(u => u.EmployeeId != null && employeeIds.Contains(u.EmployeeId.Value))
            .Select(u => u.Id)
            .ToListAsync();
        var monthLabel = $"{run.Month:00}/{run.Year}";
        foreach (var uid in userIds)
        {
            await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
            {
                UserId = uid,
                Kind = PulseHr.Domain.Entities.NotificationKind.PayrollPosted,
                TitleAr = "تم نشر راتبك",
                TitleEn = "Your payslip is ready",
                BodyAr = $"راتب {monthLabel} متاح الآن.",
                BodyEn = $"Payslip for {monthLabel} is now available.",
                Url = "/payslip",
            });
        }

        return NoContent();
    }

    [HttpDelete("runs/{id:guid}")]
    public async Task<IActionResult> DeleteRun(Guid id)
    {
        var run = await db.PayrollRuns.FindAsync(id);
        if (run == null) return NotFound(new { error = loc["PayrollRunNotFound"].Value });
        if (run.Status == PayrollRunStatus.Approved || run.Status == PayrollRunStatus.Paid)
            return BadRequest(new { error = loc["CannotDeleteApprovedRun"].Value });

        db.PayrollRuns.Remove(run);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Mark a run's disbursement state. Independent of approval status.</summary>
    [HttpPut("runs/{id:guid}/payment")]
    public async Task<IActionResult> UpdatePayment(Guid id, [FromBody] UpdatePaymentRequest req)
    {
        var run = await db.PayrollRuns.FirstOrDefaultAsync(r => r.Id == id);
        if (run == null) return NotFound(new { error = loc["PayrollRunNotFound"].Value });
        if (req.PaymentStatus != PaymentStatus.Unpaid && run.Status != PayrollRunStatus.Approved)
            return BadRequest(new { error = loc["PayrollRunMustBeApprovedForPayment"].Value });

        run.PaymentStatus = req.PaymentStatus;
        run.PaidOn = req.PaymentStatus == PaymentStatus.Paid
            ? (req.PaidOn ?? DateOnly.FromDateTime(DateTime.UtcNow))
            : null;
        run.PaymentNotes = req.Notes;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// SSC monthly contributions export in a JCSS-compatible CSV (subscriber, base, rates, contribution).
    /// Real submission to JCSS expects an XML envelope; this CSV is a conservative interim format
    /// HR can post via the JCSS portal manually.
    /// </summary>
    [HttpGet("runs/{id:guid}/ssc-export.csv")]
    public async Task<IActionResult> SscExportCsv(Guid id)
    {
        var run = await db.PayrollRuns
            .Include(r => r.Entries).ThenInclude(e => e.Employee)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (run == null) return NotFound();

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("SubscriberNumber,NationalId,EmployeeName,SscBase,EmployeeShare,EmployerShare,TotalContribution");
        foreach (var entry in run.Entries.OrderBy(e => e.Employee?.EmployeeCode))
        {
            var emp = entry.Employee!;
            var name = $"{emp.FirstNameAr} {emp.LastNameAr}".Trim();
            var totalContribution = entry.SscEmployeeShare + entry.SscEmployerShare;
            sb.Append(CsvField(emp.SscNumber))
              .Append(',').Append(CsvField(emp.NationalId))
              .Append(',').Append(CsvField(name))
              .Append(',').Append(entry.SscBase.ToString("F3"))
              .Append(',').Append(entry.SscEmployeeShare.ToString("F3"))
              .Append(',').Append(entry.SscEmployerShare.ToString("F3"))
              .Append(',').Append(totalContribution.ToString("F3"))
              .AppendLine();
        }
        var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
        var filename = $"ssc-{run.Year:D4}-{run.Month:D2}.csv";
        return File(bytes, "text/csv; charset=utf-8", filename);
    }

    /// <summary>
    /// Year-end income tax return helper. Aggregates per-employee gross / SSC / taxable / tax
    /// across all approved payroll runs in the year.
    /// </summary>
    [HttpGet("annual-tax-return.csv")]
    public async Task<IActionResult> AnnualTaxReturn([FromQuery] int year)
    {
        var rows = await db.PayrollEntries
            .Include(e => e.PayrollRun)
            .Include(e => e.Employee)
            .Where(e => e.PayrollRun!.Year == year && e.PayrollRun.Status == PayrollRunStatus.Approved)
            .GroupBy(e => new { e.EmployeeId, e.Employee!.EmployeeCode, e.Employee.NationalId,
                FirstName = e.Employee.FirstNameAr, LastName = e.Employee.LastNameAr })
            .Select(g => new
            {
                g.Key.EmployeeCode,
                g.Key.NationalId,
                Name = g.Key.FirstName + " " + g.Key.LastName,
                Gross = g.Sum(e => e.GrossSalary),
                SscEmployee = g.Sum(e => e.SscEmployeeShare),
                Taxable = g.Sum(e => e.TaxableIncome),
                Tax = g.Sum(e => e.IncomeTaxMonthly),
            })
            .OrderBy(g => g.EmployeeCode)
            .ToListAsync();

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Year,{year}");
        sb.AppendLine("EmployeeCode,NationalId,Name,AnnualGross,AnnualSscEmployee,AnnualTaxable,AnnualTax");
        foreach (var r in rows)
        {
            sb.Append(CsvField(r.EmployeeCode)).Append(',')
              .Append(CsvField(r.NationalId)).Append(',')
              .Append(CsvField(r.Name)).Append(',')
              .Append(r.Gross.ToString("F3")).Append(',')
              .Append(r.SscEmployee.ToString("F3")).Append(',')
              .Append(r.Taxable.ToString("F3")).Append(',')
              .Append(r.Tax.ToString("F3"))
              .AppendLine();
        }
        var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
        return File(bytes, "text/csv; charset=utf-8", $"annual-tax-{year}.csv");
    }

    private static string CsvField(string? value)
        => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
}

public record CreatePayrollRunRequest(int Month, int Year);
public record UpdatePaymentRequest(PaymentStatus PaymentStatus, DateOnly? PaidOn, string? Notes);
