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
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    [HttpGet("runs")]
    public async Task<IActionResult> ListRuns([FromQuery] int? year)
    {
        var query = db.PayrollRuns.AsQueryable();
        if (year.HasValue) query = query.Where(r => r.Year == year);

        var runs = await query
            .OrderByDescending(r => r.Year).ThenByDescending(r => r.Month)
            .Select(r => new
            {
                r.Id, r.Month, r.Year, r.RunDate, r.Status,
                r.TotalGross, r.TotalSscEmployee, r.TotalSscEmployer, r.TotalTax, r.TotalNet,
                EntryCount = r.Entries.Count
            })
            .ToListAsync();

        return Ok(runs);
    }

    [HttpPost("runs")]
    public async Task<IActionResult> CreateRun([FromBody] CreatePayrollRunRequest req)
    {
        if (await db.PayrollRuns.AnyAsync(r => r.Month == req.Month && r.Year == req.Year))
            return Conflict(new { error = loc["PayrollRunExists"].Value });

        var creatorId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var sscSettings = await db.SscSettings
            .Where(s => s.EffectiveYear <= req.Year && s.IsActive)
            .OrderByDescending(s => s.EffectiveYear)
            .FirstOrDefaultAsync()
            ?? new SscSettings { EmployeeRate = 0.075m, EmployerRate = 0.1425m, MonthlyCapJod = 3500m };

        var yearBrackets = (await db.TaxBrackets
            .Where(t => t.EffectiveYear <= req.Year)
            .OrderByDescending(t => t.EffectiveYear).ThenBy(t => t.SortOrder)
            .ToListAsync())
            .GroupBy(t => t.EffectiveYear)
            .OrderByDescending(g => g.Key)
            .FirstOrDefault()?.ToList() ?? [];

        var exemption = await db.TaxExemptions
            .Where(e => e.EffectiveYear <= req.Year)
            .OrderByDescending(e => e.EffectiveYear)
            .Select(e => e.IndividualAmount)
            .FirstOrDefaultAsync();
        if (exemption == 0) exemption = 9000m;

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

        foreach (var emp in employees)
        {
            var salary = emp.SalaryStructures.FirstOrDefault(s => s.IsCurrent);
            if (salary == null) continue;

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

            var monthlyTax = taxSvc.CalculateMonthly(gross, bracketDtos, exemption);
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
                TaxableIncome = Math.Max(0m, gross * 12 - exemption),
                IncomeTaxMonthly = monthlyTax,
                TotalBonuses = totalBonuses,
                OtherDeductions = totalDeductions,
                NetSalary = net,
                SscCapApplied = sscResult.CapApplied,
                Status = PayrollEntryStatus.Calculated
            });
        }

        run.TotalGross = run.Entries.Sum(e => e.GrossSalary);
        run.TotalSscEmployee = run.Entries.Sum(e => e.SscEmployeeShare);
        run.TotalSscEmployer = run.Entries.Sum(e => e.SscEmployerShare);
        run.TotalTax = run.Entries.Sum(e => e.IncomeTaxMonthly);
        run.TotalNet = run.Entries.Sum(e => e.NetSalary);

        db.PayrollRuns.Add(run);
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetRun), new { id = run.Id },
            new { run.Id, run.Status, EntryCount = run.Entries.Count });
    }

    [HttpGet("runs/{id:guid}")]
    public async Task<IActionResult> GetRun(Guid id)
    {
        var run = await db.PayrollRuns
            .Include(r => r.Entries).ThenInclude(e => e.Employee)
            .FirstOrDefaultAsync(r => r.Id == id);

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
        return NoContent();
    }

    [HttpDelete("runs/{id:guid}")]
    public async Task<IActionResult> DeleteRun(Guid id)
    {
        var run = await db.PayrollRuns.FindAsync(id);
        if (run == null) return NotFound(new { error = loc["PayrollRunNotFound"].Value });
        if (run.Status == PayrollRunStatus.Paid)
            return BadRequest(new { error = "Cannot delete a paid payroll run." });

        db.PayrollRuns.Remove(run);
        await db.SaveChangesAsync();
        return NoContent();
    }
}

public record CreatePayrollRunRequest(int Month, int Year);
